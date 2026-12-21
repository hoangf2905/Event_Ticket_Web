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
/// UC20, FR42: Ban tổ chức (hoặc Admin) gán và gỡ tài khoản Nhân viên check-in
/// cho từng sự kiện; nhân viên chỉ soát vé sự kiện được phân công.
/// </summary>
public sealed class EventStaffApiTests : IAsyncLifetime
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
    public async Task Owner_assigns_staff_by_email()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();

        var assign = await _kit.AssignAsync(
            organizer.OwnerToken, eventId, staff.Email.ToUpperInvariant(), "Cổng A, ca tối");

        Assert.Equal(HttpStatusCode.OK, assign.StatusCode);
        var body = await ReadJsonAsync(assign);
        Assert.Equal(eventId, body.GetProperty("eventId").GetGuid());
        Assert.Equal(staff.UserId, body.GetProperty("staffUserId").GetGuid());
        Assert.Equal(staff.Email, body.GetProperty("email").GetString());
        Assert.Equal("Authentication Test", body.GetProperty("fullName").GetString());
        Assert.Equal("Cổng A, ca tối", body.GetProperty("note").GetString());
        Assert.True(body.GetProperty("isActive").GetBoolean());

        var list = await _kit.SendAsync(
            HttpMethod.Get, $"/api/events/{eventId}/staff", organizer.OwnerToken);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var item = Assert.Single((await ReadJsonAsync(list)).EnumerateArray());
        Assert.Equal(body.GetProperty("id").GetGuid(), item.GetProperty("id").GetGuid());
        Assert.Equal(staff.Email, item.GetProperty("email").GetString());

        // UC20 bước 5: thông báo cho nhân viên.
        var notification = Assert.Single(_factory.EventStaffNotifier.Sent);
        Assert.Equal(staff.Email, notification.StaffEmail);
        Assert.Equal("Đêm nhạc check-in", notification.EventTitle);
        Assert.Equal("Cổng A, ca tối", notification.Note);
    }

    [Fact]
    public async Task Manager_can_assign_but_organization_staff_member_cannot()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var manager = await _kit.AddMemberAsync(organizer, OrganizationMemberRole.Manager);
        var staff = await _kit.CreateStaffAsync();

        Assert.Equal(
            HttpStatusCode.OK,
            (await _kit.AssignAsync(manager.Token, eventId, staff.Email)).StatusCode);

        // Thành viên vai Staff của tổ chức là tài khoản Khách hàng: không có vai Ban tổ chức.
        var member = await _kit.AddMemberAsync(organizer, OrganizationMemberRole.Staff);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await _kit.AssignAsync(member.Token, eventId, staff.Email)).StatusCode);
    }

    [Fact]
    public async Task Admin_can_assign_staff_for_any_event()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();
        var admin = await _kit.CreateAccountAsync("admin", SystemRoles.PlatformAdmin);

        var assign = await _kit.AssignAsync(admin.Token, eventId, staff.Email);

        Assert.Equal(HttpStatusCode.OK, assign.StatusCode);
        var assignmentId = (await ReadJsonAsync(assign)).GetProperty("id").GetGuid();
        Assert.Equal(
            HttpStatusCode.OK,
            (await _kit.SendAsync(HttpMethod.Get, $"/api/events/{eventId}/staff", admin.Token)).StatusCode);
        Assert.Equal(
            HttpStatusCode.OK,
            (await _kit.SendAsync(
                HttpMethod.Delete, $"/api/events/{eventId}/staff/{assignmentId}", admin.Token)).StatusCode);
    }

    [Fact]
    public async Task Assigning_non_staff_email_returns_404()
    {
        // UC20 ngoại lệ 1: tài khoản không có vai Nhân viên check-in.
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var customer = await _kit.CreateAccountAsync("customer", SystemRoles.Customer);
        var otherOrganizer = await _kit.CreateAccountAsync("organizer", SystemRoles.Organizer);
        var lockedStaff = await _kit.CreateStaffAsync("locked");
        await _factory.SetActiveAsync(lockedStaff.UserId, false);

        foreach (var email in new[]
        {
            customer.Email,
            otherOrganizer.Email,
            lockedStaff.Email,
            UniqueEmail("nobody")
        })
        {
            var assign = await _kit.AssignAsync(organizer.OwnerToken, eventId, email);
            Assert.Equal(HttpStatusCode.NotFound, assign.StatusCode);
            Assert.Equal("STAFF_NOT_FOUND", await ErrorCodeAsync(assign));
        }

        Assert.Empty(_factory.EventStaffNotifier.Sent);
    }

    [Fact]
    public async Task Duplicate_assignment_returns_409_and_revoked_one_can_be_reassigned()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();
        var first = await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email);
        var assignmentId = (await ReadJsonAsync(first)).GetProperty("id").GetGuid();

        // UC20 ngoại lệ 2: báo trùng, không thêm.
        var duplicate = await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("STAFF_ALREADY_ASSIGNED", await ErrorCodeAsync(duplicate));

        var revoke = await _kit.SendAsync(
            HttpMethod.Delete, $"/api/events/{eventId}/staff/{assignmentId}", organizer.OwnerToken);
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        Assert.False((await ReadJsonAsync(revoke)).GetProperty("isActive").GetBoolean());

        var again = await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email, "Cổng B");
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var reactivated = await ReadJsonAsync(again);
        Assert.Equal(assignmentId, reactivated.GetProperty("id").GetGuid());
        Assert.True(reactivated.GetProperty("isActive").GetBoolean());
        Assert.Equal("Cổng B", reactivated.GetProperty("note").GetString());
    }

    [Theory]
    [InlineData(EventStatus.Draft, false)]
    [InlineData(EventStatus.PendingApproval, false)]
    [InlineData(EventStatus.Rejected, false)]
    [InlineData(EventStatus.Cancelled, false)]
    [InlineData(EventStatus.Completed, false)]
    [InlineData(EventStatus.Published, true)]
    public async Task Only_approved_events_that_have_not_ended_accept_assignments(
        EventStatus status,
        bool ended)
    {
        // UC20 tiền điều kiện (sự kiện đã được duyệt) và ngoại lệ 3 (đã kết thúc, đã hủy).
        var organizer = await _kit.CreateOrganizerAsync();
        var startsAt = ended ? DateTimeOffset.UtcNow.AddDays(-2) : DateTimeOffset.UtcNow.AddDays(3);
        var eventId = await _kit.SeedEventAsync(
            organizer.OrganizationId, organizer.OwnerId, status, startsAt, startsAt.AddHours(3));
        var staff = await _kit.CreateStaffAsync();

        var assign = await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email);

        Assert.Equal(HttpStatusCode.Conflict, assign.StatusCode);
        Assert.Equal("EVENT_NOT_ASSIGNABLE", await ErrorCodeAsync(assign));
        Assert.Empty(_factory.EventStaffNotifier.Sent);
    }

    [Theory]
    [InlineData(EventStatus.Paused)]
    [InlineData(EventStatus.Hidden)]
    [InlineData(EventStatus.PendingApproval)]
    public async Task Events_approved_before_still_accept_assignments(EventStatus status)
    {
        // Vé đã bán vẫn cần soát khi BTC tạm dừng bán (FR19), Admin ẩn (FR67)
        // hoặc sự kiện chờ duyệt lại sau khi sửa (FR17, BR02).
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId, status);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            var evt = await db.Events.SingleAsync(x => x.Id == eventId);
            evt.PublishedAt = DateTimeOffset.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
        }
        var staff = await _kit.CreateStaffAsync();

        Assert.Equal(
            HttpStatusCode.OK,
            (await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email)).StatusCode);
    }

    [Fact]
    public async Task Assignments_of_ended_or_cancelled_events_cannot_be_revoked()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var staff = await _kit.CreateStaffAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var assignmentId = (await ReadJsonAsync(
            await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email)))
            .GetProperty("id").GetGuid();
        await SetEventStatusAsync(eventId, EventStatus.Cancelled);

        var revoke = await _kit.SendAsync(
            HttpMethod.Delete, $"/api/events/{eventId}/staff/{assignmentId}", organizer.OwnerToken);

        Assert.Equal(HttpStatusCode.Conflict, revoke.StatusCode);
        Assert.Equal("EVENT_NOT_ASSIGNABLE", await ErrorCodeAsync(revoke));
    }

    [Fact]
    public async Task Assigned_staff_can_check_in_but_unassigned_staff_cannot()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var ticket = await _kit.SeedTicketAsync(eventId, organizer.OwnerId);
        var assigned = await _kit.CreateStaffAsync("assigned");
        var unassigned = await _kit.CreateStaffAsync("unassigned");
        await _kit.AssignAsync(organizer.OwnerToken, eventId, assigned.Email);

        var denied = await _kit.ValidateAsync(unassigned.Token, eventId, ticket.QrToken);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("CHECK_IN_NOT_ASSIGNED", await ErrorCodeAsync(denied));

        Assert.Equal(
            HttpStatusCode.OK,
            (await _kit.CheckInAsync(assigned.Token, eventId, ticket.QrToken)).StatusCode);
    }

    [Fact]
    public async Task Organizer_accounts_cannot_scan_tickets_even_for_their_own_event()
    {
        // UC21: chỉ Nhân viên check-in quét vé (BR12: mỗi tài khoản một vai).
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var ticket = await _kit.SeedTicketAsync(eventId, organizer.OwnerId);

        var response = await _kit.CheckInAsync(organizer.OwnerToken, eventId, ticket.QrToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Revoked_staff_cannot_check_in()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var ticket = await _kit.SeedTicketAsync(eventId, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();
        var assignmentId = (await ReadJsonAsync(
            await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email)))
            .GetProperty("id").GetGuid();
        Assert.Equal(
            HttpStatusCode.OK,
            (await _kit.ValidateAsync(staff.Token, eventId, ticket.QrToken)).StatusCode);

        await _kit.SendAsync(
            HttpMethod.Delete, $"/api/events/{eventId}/staff/{assignmentId}", organizer.OwnerToken);

        var response = await _kit.CheckInAsync(staff.Token, eventId, ticket.QrToken);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("CHECK_IN_NOT_ASSIGNED", await ErrorCodeAsync(response));
    }

    [Fact]
    public async Task Staff_whose_role_was_changed_by_admin_cannot_check_in()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var ticket = await _kit.SeedTicketAsync(eventId, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();
        await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email);
        var admin = await _kit.CreateAccountAsync("admin", SystemRoles.PlatformAdmin);

        var change = await _kit.SendAsync(
            HttpMethod.Put,
            $"/api/platform-admin/users/{staff.UserId}/system-role",
            admin.Token,
            new { role = SystemRoles.Customer });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        // Đăng nhập lại để có token mới với vai Khách hàng.
        var token = await _kit.LoginAsync(staff.Email);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await _kit.CheckInAsync(token, eventId, ticket.QrToken)).StatusCode);
    }

    [Fact]
    public async Task My_events_lists_only_assigned_events_that_have_not_ended()
    {
        var organizer = await _kit.CreateOrganizerAsync();
        var staff = await _kit.CreateStaffAsync();
        var later = await _kit.SeedEventAsync(
            organizer.OrganizationId, organizer.OwnerId,
            startsAt: DateTimeOffset.UtcNow.AddDays(5), title: "Sự kiện sau");
        var sooner = await _kit.SeedEventAsync(
            organizer.OrganizationId, organizer.OwnerId,
            startsAt: DateTimeOffset.UtcNow.AddHours(1), title: "Sự kiện trước");
        var paused = await _kit.SeedEventAsync(
            organizer.OrganizationId, organizer.OwnerId, EventStatus.Paused,
            startsAt: DateTimeOffset.UtcNow.AddDays(2), title: "Tạm dừng bán");
        var revoked = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId, title: "Đã gỡ");
        var notAssigned = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId, title: "Không phân công");
        var cancelled = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId, title: "Bị hủy");
        foreach (var eventId in new[] { later, sooner, paused, revoked, cancelled })
        {
            Assert.Equal(
                HttpStatusCode.OK,
                (await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email)).StatusCode);
        }

        var revokedAssignment = (await ReadJsonAsync(await _kit.SendAsync(
            HttpMethod.Get, $"/api/events/{revoked}/staff", organizer.OwnerToken)))
            .EnumerateArray().Single().GetProperty("id").GetGuid();
        await _kit.SendAsync(
            HttpMethod.Delete, $"/api/events/{revoked}/staff/{revokedAssignment}", organizer.OwnerToken);
        await SetEventStatusAsync(cancelled, EventStatus.Cancelled);
        _ = notAssigned;

        var response = await _kit.SendAsync(HttpMethod.Get, "/api/check-in/my-events", staff.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = (await ReadJsonAsync(response)).EnumerateArray().ToList();
        Assert.Equal(
            [sooner, paused, later],
            items.Select(x => x.GetProperty("eventId").GetGuid()).ToArray());
        var first = items[0];
        Assert.Equal("Sự kiện trước", first.GetProperty("title").GetString());
        Assert.Equal("Nhà hát Lớn", first.GetProperty("venueName").GetString());
        // Khung giờ check-in để nhân viên biết khi nào quét được (UC21 ngoại lệ 5).
        var startsAt = first.GetProperty("startsAt").GetDateTimeOffset();
        Assert.Equal(startsAt.AddHours(-2), first.GetProperty("checkInOpensAt").GetDateTimeOffset());
        Assert.Equal(
            first.GetProperty("endsAt").GetDateTimeOffset(),
            first.GetProperty("checkInClosesAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task My_events_is_only_for_check_in_staff()
    {
        var organizer = await _kit.CreateOrganizerAsync();

        var response = await _kit.SendAsync(
            HttpMethod.Get, "/api/check-in/my-events", organizer.OwnerToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Lookup_by_email_finds_check_in_staff_before_assigning()
    {
        // UC20 bước 3–4: tìm nhân viên theo email, chọn rồi mới xác nhận phân công.
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var staff = await _kit.CreateStaffAsync();
        var customer = await _kit.CreateAccountAsync("customer", SystemRoles.Customer);
        string Path(string email) => $"/api/events/{eventId}/staff/lookup?email={Uri.EscapeDataString(email)}";

        var found = await _kit.SendAsync(HttpMethod.Get, Path($"  {staff.Email.ToUpperInvariant()} "), organizer.OwnerToken);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        var body = await ReadJsonAsync(found);
        Assert.Equal(staff.UserId, body.GetProperty("userId").GetGuid());
        Assert.Equal(staff.Email, body.GetProperty("email").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("fullName").GetString()));
        Assert.False(body.GetProperty("alreadyAssigned").GetBoolean());
        // Tra cứu không phân công, không gửi thông báo.
        Assert.Empty(_factory.EventStaffNotifier.Sent);

        await _kit.AssignAsync(organizer.OwnerToken, eventId, staff.Email);
        var again = await ReadJsonAsync(await _kit.SendAsync(HttpMethod.Get, Path(staff.Email), organizer.OwnerToken));
        Assert.True(again.GetProperty("alreadyAssigned").GetBoolean());

        // UC20 ngoại lệ 1: không phải tài khoản Nhân viên check-in.
        var notStaff = await _kit.SendAsync(HttpMethod.Get, Path(customer.Email), organizer.OwnerToken);
        Assert.Equal(HttpStatusCode.NotFound, notStaff.StatusCode);
        Assert.Equal("STAFF_NOT_FOUND", await ErrorCodeAsync(notStaff));

        // NFR01: BTC tổ chức khác không tra cứu được trên sự kiện này.
        var other = await _kit.CreateOrganizerAsync();
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await _kit.SendAsync(HttpMethod.Get, Path(staff.Email), other.OwnerToken)).StatusCode);
    }

    [Fact]
    public async Task Organizer_of_other_org_cannot_assign()
    {
        // NFR01: Ban tổ chức chỉ thao tác dữ liệu sự kiện của mình.
        var organizer = await _kit.CreateOrganizerAsync();
        var eventId = await _kit.SeedEventAsync(organizer.OrganizationId, organizer.OwnerId);
        var other = await _kit.CreateOrganizerAsync();
        var staff = await _kit.CreateStaffAsync();

        var assign = await _kit.AssignAsync(other.OwnerToken, eventId, staff.Email);
        Assert.Equal(HttpStatusCode.NotFound, assign.StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await _kit.SendAsync(HttpMethod.Get, $"/api/events/{eventId}/staff", other.OwnerToken)).StatusCode);
    }

    private async Task SetEventStatusAsync(Guid eventId, EventStatus status)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var evt = await db.Events.SingleAsync(x => x.Id == eventId);
        evt.Status = status;
        await db.SaveChangesAsync();
    }
}
