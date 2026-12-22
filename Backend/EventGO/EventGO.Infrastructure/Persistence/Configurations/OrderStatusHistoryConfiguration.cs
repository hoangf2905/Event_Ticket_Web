using EventGO.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventGO.Infrastructure.Persistence.Configurations;

public sealed class OrderStatusHistoryConfiguration : IEntityTypeConfiguration<OrderStatusHistory>
{
    public void Configure(EntityTypeBuilder<OrderStatusHistory> builder)
    {
        builder.ToTable("OrderStatusHistories", table =>
        {
            table.HasCheckConstraint(
                "CK_OrderStatusHistories_FromStatus",
                "[FromStatus] IS NULL OR [FromStatus] IN (0, 1, 2, 3, 4)");
            table.HasCheckConstraint(
                "CK_OrderStatusHistories_ToStatus",
                "[ToStatus] IN (0, 1, 2, 3, 4)");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.FromStatus).HasConversion<int?>();
        builder.Property(x => x.ToStatus).HasConversion<int>();
        builder.HasIndex(x => new { x.OrderId, x.ChangedAt });
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
    }
}
