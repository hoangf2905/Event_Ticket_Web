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

        // Chưa được phân công → 403.
        var notAssigned = await _kit.ValidateAsync(staff.Token, eventA, ticket.QrToken);
        Assert.Equal(HttpStatusCode.Forbidden, notAssigned.StatusCode);
        Assert.Equal("CHECK_IN_NOT_ASSIGNED", await ErrorCodeAsync(notAssigned));

        await _kit.AssignAsync(organizer.OwnerToken, eventA, staff.Email);
        var valid = await _kit.ValidateAsync(staff.Token, eventA, ticket.QrToken);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        var validBody = await ReadJsonAsync(valid);
        Assert.Equal("cu***@example.com", validBody.GetProperty("customerEmail").GetString());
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
        var ofCancelledEvent = await _kit.SeedTicketAsync(cancelledEvent, organizer.OwnerId);
        await SetEventStatusAsync(cancelledEvent, EventStatus.Cancelled);

        foreach (var (eventId, qrToken) in new[]
        {
            (liveEvent, refunded.QrToken),
            (liveEvent, cancelledOrder.QrToken),
            (cancelledEvent, ofCancelledEvent.QrToken)
        })
        {
            var validate = await _kit.ValidateAsync(staff.Token, eventId, qrToken);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, validate.StatusCode);
            Assert.Equal("TICKET_NOT_VALID", await ErrorCodeAsync(validate));

            Assert.Equal(
                HttpStatusCode.UnprocessableEntity,
                (await _kit.CheckInAsync(staff.Token, eventId, qrToken)).StatusCode);
        }

        // Không vé nào bị đánh dấu đã dùng.
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(0, await dbContext.CheckIns.CountAsync());
        Assert.False(await dbContext.Tickets.AnyAsync(x => x.Status == TicketStatus.Used));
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

    private async Task SetEventStatusAsync(Guid eventId, EventStatus status)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var evt = await db.Events.SingleAsync(x => x.Id == eventId);
        evt.Status = status;
        await db.SaveChangesAsync();
    }
}
