using EventGO.Domain.Entities;
using EventGO.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Infrastructure.Persistence;

public class EventGoDbContext
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public EventGoDbContext(
        DbContextOptions<EventGoDbContext> options)
        : base(options)
    {
    }

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<OrganizationMember> OrganizationMembers
        => Set<OrganizationMember>();

    public DbSet<EventCategory> EventCategories => Set<EventCategory>();

    public DbSet<Event> Events => Set<Event>();

    public DbSet<SavedEvent> SavedEvents => Set<SavedEvent>();

    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();

    public DbSet<EventDocument> EventDocuments => Set<EventDocument>();

    public DbSet<EventImage> EventImages => Set<EventImage>();

    public DbSet<EventApprovalHistory> EventApprovalHistories
        => Set<EventApprovalHistory>();

    public DbSet<TicketType> TicketTypes => Set<TicketType>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    public DbSet<OrderStatusHistory> OrderStatusHistories
        => Set<OrderStatusHistory>();

    public DbSet<Reservation> Reservations => Set<Reservation>();

    public DbSet<ReservationItem> ReservationItems
        => Set<ReservationItem>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<Ticket> Tickets => Set<Ticket>();

    public DbSet<EventStaffAssignment> EventStaffAssignments
        => Set<EventStaffAssignment>();

    public DbSet<CheckIn> CheckIns => Set<CheckIn>();

    public DbSet<CheckInAnomaly> CheckInAnomalies => Set<CheckInAnomaly>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<EmailConfirmationToken> EmailConfirmationTokens => Set<EmailConfirmationToken>();

    public DbSet<AdminAuditLog> AdminAuditLogs => Set<AdminAuditLog>();

    public DbSet<OrganizerApplication> OrganizerApplications
        => Set<OrganizerApplication>();

    public DbSet<EmailOutboxMessage> EmailOutboxMessages
        => Set<EmailOutboxMessage>();

    /// <summary>
    /// Gắn ở đây thay vì lúc đăng ký DI để mọi cách tạo context (app, test,
    /// migration) đều ghi lịch sử trạng thái đơn.
    /// </summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.AddInterceptors(OrderStatusHistoryInterceptor.Instance);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(
            typeof(EventGoDbContext).Assembly);
    }
}
