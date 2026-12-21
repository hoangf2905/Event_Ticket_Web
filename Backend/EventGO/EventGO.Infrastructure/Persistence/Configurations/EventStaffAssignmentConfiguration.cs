using EventGO.Domain.Entities;
using EventGO.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventGO.Infrastructure.Persistence.Configurations;

public class EventStaffAssignmentConfiguration
    : IEntityTypeConfiguration<EventStaffAssignment>
{
    public void Configure(
        EntityTypeBuilder<EventStaffAssignment> builder)
    {
        builder.ToTable("EventStaffAssignments");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Note)
            .HasMaxLength(100);

        // Một nhân viên chỉ có một bản ghi phân công cho mỗi sự kiện;
        // gỡ rồi gán lại thì kích hoạt lại bản ghi cũ.
        builder.HasIndex(x => new
        {
            x.EventId,
            x.StaffUserId
        }).IsUnique();

        builder.HasOne<Event>()
            .WithMany()
            .HasForeignKey(x => x.EventId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.StaffUserId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.AssignedByUserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
