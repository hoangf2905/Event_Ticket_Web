using System.Net;
using EventGO.Application.Authentication;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static EventGO.Tests.CheckInTestKit;

namespace EventGO.Tests;

/// <summary>
/// UC21, BR09, FR43–FR47: Nhân viên check-in quét và xác thực vé QR
/// cho sự kiện được phân công.
/// </summary>
public sealed class CheckInApiTests : IAsyncLifetime
{
    private readonly AuthApiFactory _factory = new();
    private HttpClient _client = null!;
    private CheckInTestKit _kit = null!;

    public async ValueTask InitializeAsync()
    {
        _client = _factory.CreateClient();
        _kit = new CheckInTestKit(_factory, _client);
        await _kit.InitializeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Check_in_requires_active_assignment_for_the_same_event()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventA = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var eventB = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var ticket = await _kit.SeedTicketAsync(eventA, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();

        // Chưa được phân công → 403 (UC21 ngoại lệ 6).
        var notAssigned = await _kit.ValidateAsync(staff.Token, eventA, ticket.QrToken);
        Assert.Equal(HttpStatusCode.Forbidden, notAssigned.StatusCode);
        Assert.Equal("CHECK_IN_NOT_ASSIGNED", await ErrorCodeAsync(notAssigned));

        await _kit.AssignAsync(organizer.OwnerToken, eventA, staff.Email);
        var valid = await _kit.ValidateAsync(staff.Token, eventA, ticket.QrToken);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        var validBody = await ReadJsonAsync(valid);
        Assert.Equal("cu***@example.com", validBody.GetProperty("customerEmail").GetString());
        Assert.Equal("Standard", validBody.GetProperty("ticketTypeName").GetString());
        Assert.False(validBody.GetProperty("isCheckedIn").GetBoolean());

        // Vé của sự kiện A mang sang sự kiện B: phải có phân công ở B.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await _kit.ValidateAsync(staff.Token, eventB, ticket.QrToken)).StatusCode);

        // Check-in một lần duy nhất.
        Assert.Equal(
            HttpStatusCode.OK,
            (await _kit.CheckInAsync(staff.Token, eventA, ticket.QrToken)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await _kit.CheckInAsync(staff.Token, eventA, ticket.QrToken)).StatusCode);
    }

    [Fact]
    public async Task Check_in_saves_time_and_staff_and_reused_ticket_shows_previous_time()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var ticket = await _kit.SeedTicketAsync(eventId, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();
        await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email);

        var first = await _kit.CheckInAsync(staff.Token, eventId, ticket.QrToken);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstBody = await ReadJsonAsync(first);
        Assert.Equal("Used", firstBody.GetProperty("status").GetString());
        var checkedInAt = firstBody.GetProperty("checkedInAt").GetDateTimeOffset();

        // UC21 ngoại lệ 1: "Không hợp lệ – đã sử dụng" kèm thời điểm check-in trước đó.
        var again = await _kit.CheckInAsync(staff.Token, eventId, ticket.QrToken);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var againBody = await ReadJsonAsync(again);
        Assert.Equal("TICKET_ALREADY_CHECKED_IN", againBody.GetProperty("error").GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(againBody.GetProperty("message").GetString()));
        Assert.Equal(
            checkedInAt,
            againBody.GetProperty("ticket").GetProperty("checkedInAt").GetDateTimeOffset(),
            TimeSpan.FromMilliseconds(1));

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var checkIn = await db.CheckIns.SingleAsync();
        var assignment = await db.EventStaffAssignments.SingleAsync(x => x.Id == checkIn.EventStaffAssignmentId);
        Assert.Equal(staff.UserId, assignment.StaffUserId);
        Assert.Equal("Cổng A", checkIn.GateName);

        // FR46: dùng lại vé được ghi nhận bất thường.
        var anomaly = await db.CheckInAnomalies.SingleAsync();
        Assert.Equal(CheckInAnomalyKind.TicketReused, anomaly.Kind);
        Assert.Equal(ticket.TicketId, anomaly.TicketId);
        Assert.Equal(eventId, anomaly.EventId);
        Assert.Equal(staff.UserId, anomaly.StaffUserId);
    }

    [Fact]
    public async Task Ticket_of_another_event_is_rejected_as_wrong_event_and_logged()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventA = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId, title: "Sự kiện A");
        var eventB = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId, title: "Sự kiện B");
        var ticket = await _kit.SeedTicketAsync(eventA, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();
        await _kit.AssignAsync(organizer.OwnerToken, eventB, staff.Email);

        // UC21 ngoại lệ 3, sơ đồ 4S: 400 "Sai sự kiện", không lộ thông tin khách của sự kiện khác.
        var validate = await _kit.ValidateAsync(staff.Token, eventB, ticket.QrToken);
        Assert.Equal(HttpStatusCode.BadRequest, validate.StatusCode);
        var validateBody = await ReadJsonAsync(validate);
        Assert.Equal("TICKET_WRONG_EVENT", validateBody.GetProperty("error").GetProperty("code").GetString());
        Assert.False(validateBody.TryGetProperty("ticket", out _));

        var checkIn = await _kit.CheckInAsync(staff.Token, eventB, ticket.QrToken);
        Assert.Equal(HttpStatusCode.BadRequest, checkIn.StatusCode);
        Assert.Equal("TICKET_WRONG_EVENT", await ErrorCodeAsync(checkIn));

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(0, await db.CheckIns.CountAsync());
        Assert.Equal(TicketStatus.Valid, (await db.Tickets.SingleAsync()).Status);
        // Tra cứu không ghi bất thường; lượt quét vào cổng thì có.
        var anomaly = await db.CheckInAnomalies.SingleAsync();
        Assert.Equal(CheckInAnomalyKind.WrongEvent, anomaly.Kind);
        Assert.Equal(eventB, anomaly.EventId);
        Assert.Equal(ticket.TicketId, anomaly.TicketId);
    }

    [Fact]
    public async Task Fake_token_or_code_is_rejected_and_logged_for_fraud_review()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();
        await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email);

        // Sơ đồ 4S: vé không tồn tại → 400 "Không hợp lệ" kèm lý do.
        var fakeQr = await _kit.CheckInAsync(staff.Token, eventId, "qr-gia-mao");
        Assert.Equal(HttpStatusCode.BadRequest, fakeQr.StatusCode);
        Assert.Equal("TICKET_NOT_FOUND", await ErrorCodeAsync(fakeQr));

        var fakeCode = await _kit.CheckInByCodeAsync(staff.Token, eventId, "TKT-0000-0000-0000");
        Assert.Equal(HttpStatusCode.BadRequest, fakeCode.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var anomalies = await db.CheckInAnomalies.ToListAsync();
        Assert.Equal(2, anomalies.Count);
        Assert.All(anomalies, x =>
        {
            Assert.Equal(CheckInAnomalyKind.UnknownTicket, x.Kind);
            Assert.Null(x.TicketId);
            Assert.Equal(eventId, x.EventId);
        });
        // Không lưu token QR thô vào bảng bất thường.
        Assert.DoesNotContain(anomalies, x => x.Detail is not null && x.Detail.Contains("qr-gia-mao"));
    }

    [Fact]
    public async Task Tickets_of_refunded_or_cancelled_orders_or_cancelled_events_cannot_check_in()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var staff = await _kit.CreateStaffAsync();
        var liveEvent = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var cancelledEvent = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        await _kit.AssignAsync(organizer.OwnerToken, liveEvent, staff.Email);
        await _kit.AssignAsync(organizer.OwnerToken, cancelledEvent, staff.Email);
        var refunded = await _kit.SeedTicketAsync(liveEvent, organizer.OwnerId, OrderStatus.Refunded);
        var cancelledOrder = await _kit.SeedTicketAsync(liveEvent, organizer.OwnerId, OrderStatus.Cancelled);
        var cancelledTicket = await _kit.SeedTicketAsync(liveEvent, organizer.OwnerId, ticketStatus: TicketStatus.Cancelled);
        var ofCancelledEvent = await _kit.SeedTicketAsync(cancelledEvent, organizer.OwnerId);
        await _kit.UpdateEventAsync(cancelledEvent, x => x.Status = EventStatus.Cancelled);

        // UC21 ngoại lệ 4: từ chối và nêu lý do; sơ đồ 4S: vé đã hủy → 409.
        foreach (var (eventId, qrToken, reason) in new[]
        {
            (liveEvent, refunded.QrToken, "ORDER_REFUNDED"),
            (liveEvent, cancelledOrder.QrToken, "ORDER_CANCELLED"),
            (liveEvent, cancelledTicket.QrToken, "TICKET_CANCELLED"),
            (cancelledEvent, ofCancelledEvent.QrToken, "EVENT_CANCELLED")
        })
        {
            var validate = await _kit.ValidateAsync(staff.Token, eventId, qrToken);
            Assert.Equal(HttpStatusCode.Conflict, validate.StatusCode);
            var body = await ReadJsonAsync(validate);
            Assert.Equal("TICKET_NOT_VALID", body.GetProperty("error").GetProperty("code").GetString());
            Assert.Equal(reason, body.GetProperty("reason").GetString());
            Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));

            var checkIn = await _kit.CheckInAsync(staff.Token, eventId, qrToken);
            Assert.Equal(HttpStatusCode.Conflict, checkIn.StatusCode);
            Assert.Equal(reason, (await ReadJsonAsync(checkIn)).GetProperty("reason").GetString());
        }

        // Không vé nào bị đánh dấu đã dùng; mỗi lượt quét vé hủy/hoàn được ghi bất thường (BR09).
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(0, await dbContext.CheckIns.CountAsync());
        Assert.False(await dbContext.Tickets.AnyAsync(x => x.Status == TicketStatus.Used));
        var anomalies = await dbContext.CheckInAnomalies.ToListAsync();
        Assert.Equal(4, anomalies.Count);
        Assert.All(anomalies, x => Assert.Equal(CheckInAnomalyKind.TicketNotUsable, x.Kind));
        Assert.Equal(
            new[] { "EVENT_CANCELLED", "ORDER_CANCELLED", "ORDER_REFUNDED", "TICKET_CANCELLED" },
            anomalies.Select(x => x.Detail).Order());
    }

    [Fact]
    public async Task Check_in_outside_allowed_window_is_rejected_with_the_window()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var staff = await _kit.CreateStaffAsync();
        var startsAt = DateTimeOffset.UtcNow.AddHours(3);
        var endsAt = startsAt.AddHours(4);
        var tooEarly = await _kit.SeedEventAsync(
            organizer.OrganizationId, organizer.OwnerId, startsAt: startsAt, endsAt: endsAt);
        var ended = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        await _kit.AssignAsync(organizer.OwnerToken, tooEarly, staff.Email);
        await _kit.AssignAsync(organizer.OwnerToken, ended, staff.Email);
        await _kit.UpdateEventAsync(ended, x =>
        {
            x.StartsAt = DateTimeOffset.UtcNow.AddHours(-5);
            x.EndsAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        });
        var earlyTicket = await _kit.SeedTicketAsync(tooEarly, organizer.OwnerId);
        var endedTicket = await _kit.SeedTicketAsync(ended, organizer.OwnerId);

        // UC21 ngoại lệ 5: mở 2 giờ trước giờ bắt đầu, đóng lúc kết thúc.
        var early = await _kit.CheckInAsync(staff.Token, tooEarly, earlyTicket.QrToken);
        Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        var earlyBody = await ReadJsonAsync(early);
        Assert.Equal("CHECK_IN_OUTSIDE_WINDOW", earlyBody.GetProperty("error").GetProperty("code").GetString());
        var window = earlyBody.GetProperty("window");
        Assert.Equal(startsAt.AddHours(-2), window.GetProperty("opensAt").GetDateTimeOffset(), TimeSpan.FromSeconds(1));
        Assert.Equal(endsAt, window.GetProperty("closesAt").GetDateTimeOffset(), TimeSpan.FromSeconds(1));

        var validateEarly = await _kit.ValidateAsync(staff.Token, tooEarly, earlyTicket.QrToken);
        Assert.Equal("CHECK_IN_OUTSIDE_WINDOW", await ErrorCodeAsync(validateEarly));

        var late = await _kit.CheckInAsync(staff.Token, ended, endedTicket.QrToken);
        Assert.Equal(HttpStatusCode.BadRequest, late.StatusCode);
        Assert.Equal("CHECK_IN_OUTSIDE_WINDOW", await ErrorCodeAsync(late));

        // Sơ đồ 4A: quét ngoài giờ bị từ chối và ghi log (UC25); tra cứu thì không ghi.
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(0, await db.CheckIns.CountAsync());
        var anomalies = await db.CheckInAnomalies.ToListAsync();
        Assert.Equal(2, anomalies.Count);
        Assert.All(anomalies, x => Assert.Equal(CheckInAnomalyKind.OutsideWindow, x.Kind));
        Assert.Equal(
            new[] { earlyTicket.TicketId, endedTicket.TicketId }.Order(),
            anomalies.Select(x => x.TicketId!.Value).Order());
    }

    [Fact]
    public async Task Manual_ticket_code_follows_the_same_rules_as_qr()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var ticket = await _kit.SeedTicketAsync(eventId, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();
        await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email);

        // Nhập tay: bỏ khoảng trắng, không phân biệt hoa thường.
        var typed = $"  {ticket.TicketCode.ToLowerInvariant()} ";
        var validate = await _kit.ValidateByCodeAsync(staff.Token, eventId, typed);
        Assert.Equal(HttpStatusCode.OK, validate.StatusCode);
        Assert.Equal(ticket.TicketCode, (await ReadJsonAsync(validate)).GetProperty("ticketCode").GetString());

        Assert.Equal(HttpStatusCode.OK, (await _kit.CheckInByCodeAsync(staff.Token, eventId, typed)).StatusCode);
        // Đã quét bằng mã thì QR cũng bị chặn: cùng một vé.
        Assert.Equal(HttpStatusCode.Conflict, (await _kit.CheckInAsync(staff.Token, eventId, ticket.QrToken)).StatusCode);

        // Phải gửi đúng một trong hai: QR hoặc mã vé.
        var neither = await _kit.SendAsync(
            HttpMethod.Post, $"/api/events/{eventId}/check-in", staff.Token, new { gateName = "Cổng A" });
        Assert.Equal(HttpStatusCode.BadRequest, neither.StatusCode);
        var both = await _kit.SendAsync(
            HttpMethod.Post,
            $"/api/events/{eventId}/check-in/validate",
            staff.Token,
            new { qrToken = ticket.QrToken, ticketCode = ticket.TicketCode });
        Assert.Equal(HttpStatusCode.BadRequest, both.StatusCode);
    }

    [Fact]
    public async Task Stats_show_checked_in_against_sold_for_staff_and_organizer()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var otherEvent = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var first = await _kit.SeedTicketAsync(eventId, organizer.OwnerId);
        await _kit.SeedTicketAsync(eventId, organizer.OwnerId);
        await _kit.SeedTicketAsync(eventId, organizer.OwnerId);
        // Không tính vé đã hoàn tiền và vé của sự kiện khác.
        await _kit.SeedTicketAsync(eventId, organizer.OwnerId, OrderStatus.Refunded);
        await _kit.SeedTicketAsync(otherEvent, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();
        await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email);
        Assert.Equal(HttpStatusCode.OK, (await _kit.CheckInAsync(staff.Token, eventId, first.QrToken)).StatusCode);

        foreach (var token in new[] { staff.Token, organizer.OwnerToken })
        {
            var stats = await _kit.StatsAsync(token, eventId);
            Assert.Equal(HttpStatusCode.OK, stats.StatusCode);
            var body = await ReadJsonAsync(stats);
            Assert.Equal(eventId, body.GetProperty("eventId").GetGuid());
            Assert.Equal(1, body.GetProperty("checkedIn").GetInt32());
            Assert.Equal(3, body.GetProperty("sold").GetInt32());
        }

        // Nhân viên chưa được phân công và BTC của tổ chức khác không xem được.
        var otherStaff = await _kit.CreateStaffAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await _kit.StatsAsync(otherStaff.Token, eventId)).StatusCode);
        var otherOrganizer = await _kit.CreateOrganizerAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await _kit.StatsAsync(otherOrganizer.OwnerToken, eventId)).StatusCode);
        // FR47: số liệu cho nhân viên và Ban tổ chức của sự kiện, không mở cho vai khác.
        var admin = await _kit.CreateAccountAsync("admin", SystemRoles.PlatformAdmin);
        Assert.Equal(HttpStatusCode.Forbidden, (await _kit.StatsAsync(admin.Token, eventId)).StatusCode);
    }

    [Fact]
    public async Task Locked_staff_account_cannot_check_in()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var ticket = await _kit.SeedTicketAsync(eventId, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();
        await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email);
        var admin = await _kit.CreateAccountAsync("admin", SystemRoles.PlatformAdmin);

        var lockAccount = await _kit.SendAsync(
            HttpMethod.Put,
            $"/api/platform-admin/users/{staff.UserId}/status",
            admin.Token,
            new { isActive = false });
        Assert.Equal(HttpStatusCode.OK, lockAccount.StatusCode);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await _kit.CheckInAsync(staff.Token, eventId, ticket.QrToken)).StatusCode);
    }
}
