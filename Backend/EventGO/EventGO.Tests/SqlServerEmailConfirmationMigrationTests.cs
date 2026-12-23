using EventGO.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// Migration AddEmailConfirmationTokens (FR07): tài khoản có sẵn được coi là đã
/// xác nhận email, nên vẫn đăng nhập được sau khi bật xác nhận email.
/// </summary>
public sealed class SqlServerEmailConfirmationMigrationTests
{
    private const string PreviousMigration = "20261222082535_AddOrderStatusHistories";

    private static string Server()
    {
        var server = Environment.GetEnvironmentVariable("EVENTGO_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server)) Assert.Skip("Set EVENTGO_TEST_SQLSERVER to an isolated SQL Server instance.");
        return server!;
    }

    [Fact]
    public async Task Up_marks_existing_accounts_confirmed()
    {
        var builder = new SqlConnectionStringBuilder(Server())
        {
            InitialCatalog = $"EventGO_EmailConfirmationMigrationTests_{Guid.NewGuid():N}",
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

            var userId = Guid.NewGuid();
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO [AspNetUsers] ([Id], [FullName], [IsActive], [MustChangePassword], [CreatedAt],
                    [UserName], [NormalizedUserName], [Email], [NormalizedEmail], [EmailConfirmed],
                    [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnabled], [AccessFailedCount])
                VALUES ({userId}, N'Khách cũ', 1, 0, {DateTimeOffset.UtcNow.AddDays(-30)},
                    'old@example.com', 'OLD@EXAMPLE.COM', 'old@example.com', 'OLD@EXAMPLE.COM', 0,
                    0, 0, 1, 0);
                """);

            await migrator.MigrateAsync("AddEmailConfirmationTokens");

            var user = await context.Users.AsNoTracking().SingleAsync(x => x.Id == userId);
            Assert.True(user.EmailConfirmed);
            Assert.Equal(0, await context.EmailConfirmationTokens.CountAsync());
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }
}
