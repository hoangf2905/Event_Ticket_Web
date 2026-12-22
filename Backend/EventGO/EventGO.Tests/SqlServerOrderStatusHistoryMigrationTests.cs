using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// Migration AddOrderStatusHistories (FR61): đơn có sẵn được bổ sung dòng "tạo đơn"
/// và, nếu đã thanh toán, dòng "chờ thanh toán → đã thanh toán" đúng thời điểm.
/// Câu lệnh là T-SQL nên chạy trên SQL Server.
/// </summary>
public sealed class SqlServerOrderStatusHistoryMigrationTests
{
    private const string PreviousMigration = "20261221131557_AddPasswordResetTokens";

    private static string Server()
    {
        var server = Environment.GetEnvironmentVariable("EVENTGO_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server)) Assert.Skip("Set EVENTGO_TEST_SQLSERVER to an isolated SQL Server instance.");
        return server!;
    }

    [Fact]
    public async Task Up_backfills_created_and_paid_history()
    {
        var builder = new SqlConnectionStringBuilder(Server())
        {
            InitialCatalog = $"EventGO_OrderHistoryMigrationTests_{Guid.NewGuid():N}",
            TrustServerCertificate = true
        };
        var options = new DbContextOptionsBuilder<EventGoDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        await using var context = new EventGoDbContext(options);
        try
        {
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);

            var createdAt = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
            var paidAt = createdAt.AddMinutes(4);
            var pendingId = Guid.NewGuid();
            var paidId = Guid.NewGuid();

            // Bảng lịch sử chưa có ở migration trước nên chèn đơn bằng SQL thô;
            // tắt khóa ngoại để không phải dựng sự kiện, giữ chỗ, tài khoản.
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                ALTER TABLE [Orders] NOCHECK CONSTRAINT ALL;
                INSERT INTO [Orders] ([Id], [OrderCode], [UserId], [EventId], [ReservationId], [CustomerName],
                    [CustomerEmail], [CustomerPhone], [TotalAmount], [Currency], [Status], [CreatedAt], [ExpiresAt], [PaidAt])
                VALUES
                    ({pendingId}, {"EGO-pending"}, {Guid.NewGuid()}, {Guid.NewGuid()}, {Guid.NewGuid()}, N'Khách A',
                     'a@example.com', '0900000000', 100000, 'VND', 0, {createdAt}, {createdAt.AddMinutes(15)}, NULL),
                    ({paidId}, {"EGO-paid"}, {Guid.NewGuid()}, {Guid.NewGuid()}, {Guid.NewGuid()}, N'Khách B',
                     'b@example.com', '0900000000', 100000, 'VND', 1, {createdAt}, {createdAt.AddMinutes(15)}, {paidAt});
                """);

            await migrator.MigrateAsync("AddOrderStatusHistories");

            var history = await context.OrderStatusHistories.AsNoTracking()
                .OrderBy(x => x.ChangedAt)
                .ToListAsync();

            var pending = Assert.Single(history, x => x.OrderId == pendingId);
            Assert.Null(pending.FromStatus);
            Assert.Equal(OrderStatus.PendingPayment, pending.ToStatus);
            Assert.Equal(createdAt, pending.ChangedAt);

            var paid = history.Where(x => x.OrderId == paidId).ToList();
            Assert.Equal(2, paid.Count);
            Assert.Null(paid[0].FromStatus);
            Assert.Equal(createdAt, paid[0].ChangedAt);
            Assert.Equal(OrderStatus.PendingPayment, paid[1].FromStatus);
            Assert.Equal(OrderStatus.Paid, paid[1].ToStatus);
            Assert.Equal(paidAt, paid[1].ChangedAt);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }
}
