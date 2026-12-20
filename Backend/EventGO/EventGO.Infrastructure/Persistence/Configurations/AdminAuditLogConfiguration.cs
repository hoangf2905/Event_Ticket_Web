using EventGO.Domain.Entities;
using EventGO.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventGO.Infrastructure.Persistence.Configurations;

public class AdminAuditLogConfiguration : IEntityTypeConfiguration<AdminAuditLog>
{
    public void Configure(EntityTypeBuilder<AdminAuditLog> builder)
    {
        builder.ToTable("AdminAuditLogs");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Action)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.TargetType)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.TargetId)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.BeforeJson)
            .HasColumnType("nvarchar(max)");

        builder.Property(x => x.AfterJson)
            .HasColumnType("nvarchar(max)");

        builder.Property(x => x.Reason)
            .HasMaxLength(2000);

        builder.Property(x => x.IpAddress)
            .HasMaxLength(45);

        builder.Property(x => x.CorrelationId)
            .HasMaxLength(64);

        builder.HasIndex(x => x.CreatedAt);
        builder.HasIndex(x => new { x.ActorUserId, x.CreatedAt });
        builder.HasIndex(x => new { x.Action, x.CreatedAt });
        // Lịch sử của một đối tượng và tra theo CorrelationId.
        builder.HasIndex(x => new { x.TargetType, x.TargetId, x.CreatedAt });
        builder.HasIndex(x => x.CorrelationId);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.ActorUserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
