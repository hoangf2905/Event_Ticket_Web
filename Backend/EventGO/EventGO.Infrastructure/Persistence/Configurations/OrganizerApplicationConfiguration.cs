using EventGO.Domain.Entities;
using EventGO.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventGO.Infrastructure.Persistence.Configurations;

public class OrganizerApplicationConfiguration
    : IEntityTypeConfiguration<OrganizerApplication>
{
    public void Configure(EntityTypeBuilder<OrganizerApplication> builder)
    {
        builder.ToTable("OrganizerApplications", table =>
        {
            table.HasCheckConstraint(
                "CK_OrganizerApplications_Status",
                "[Status] IN (0, 1, 2)");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.OrganizationName)
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(x => x.ContactEmail)
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.ContactPhone)
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasMaxLength(2000)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<int>();

        builder.Property(x => x.ReviewNote)
            .HasMaxLength(2000);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        // UC04 ngoại lệ 4: không gửi trùng khi đang có yêu cầu chờ duyệt.
        // Chặn ở tầng dữ liệu để hai request đồng thời không cùng lọt qua.
        builder.HasIndex(x => x.UserId)
            .IsUnique()
            .HasFilter("[Status] = 0")
            .HasDatabaseName("IX_OrganizerApplications_UserId_Pending");

        builder.HasIndex(x => new { x.UserId, x.CreatedAt });
        builder.HasIndex(x => new { x.Status, x.CreatedAt });

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.ReviewedByUserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
