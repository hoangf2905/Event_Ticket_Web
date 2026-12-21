using EventGO.Domain.Entities;
using EventGO.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventGO.Infrastructure.Persistence.Configurations;

public class CheckInAnomalyConfiguration : IEntityTypeConfiguration<CheckInAnomaly>
{
    public void Configure(EntityTypeBuilder<CheckInAnomaly> builder)
    {
        builder.ToTable("CheckInAnomalies");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Detail)
            .HasMaxLength(50);

        builder.HasIndex(x => new { x.EventId, x.OccurredAt });

        builder.HasIndex(x => x.TicketId);

        builder.HasIndex(x => x.StaffUserId);

        builder.HasOne<Event>()
            .WithMany()
            .HasForeignKey(x => x.EventId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Ticket>()
            .WithMany()
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.StaffUserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
