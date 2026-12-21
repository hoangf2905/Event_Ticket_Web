using EventGO.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventGO.Infrastructure.Persistence.Configurations;

public class EmailOutboxMessageConfiguration
    : IEntityTypeConfiguration<EmailOutboxMessage>
{
    public void Configure(EntityTypeBuilder<EmailOutboxMessage> builder)
    {
        builder.ToTable("EmailOutboxMessages", table =>
        {
            table.HasCheckConstraint(
                "CK_EmailOutboxMessages_Attempts",
                "[Attempts] >= 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Recipients)
            .HasMaxLength(4000)
            .IsRequired();

        builder.Property(x => x.BccRecipients)
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(x => x.Subject)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(x => x.Body)
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(x => x.LastError)
            .HasMaxLength(2000);

        // Tác vụ nền chỉ đọc email chưa gửi, chưa bỏ cuộc, đã tới giờ thử.
        builder.HasIndex(x => x.NextAttemptAt)
            .HasDatabaseName("IX_EmailOutboxMessages_Due")
            .HasFilter("[SentAt] IS NULL AND [FailedAt] IS NULL");
    }
}
