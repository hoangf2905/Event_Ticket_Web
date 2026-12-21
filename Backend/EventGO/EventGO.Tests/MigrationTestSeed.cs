using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Tests;

/// <summary>
/// Gieo dữ liệu cho test migration bằng SQL thô: lớp thực thể hiện tại có thể có cột mà
/// lược đồ ở migration cũ chưa có (ví dụ MustChangePassword), nên không thêm qua EF.
/// </summary>
internal static class MigrationTestSeed
{
    /// <summary>Thêm tài khoản đang hoạt động với một vai hệ thống; trả về Id tài khoản.</summary>
    public static async Task<Guid> InsertUserAsync(EventGoDbContext context, string name, Guid roleId)
    {
        var id = Guid.NewGuid();
        var email = $"{name}-{Guid.NewGuid():N}@example.com";
        var normalized = email.ToUpperInvariant();
        var stamp = Guid.NewGuid().ToString();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO [AspNetUsers] ([Id], [UserName], [NormalizedUserName], [Email], [NormalizedEmail],
                [EmailConfirmed], [FullName], [IsActive], [CreatedAt], [SecurityStamp], [PhoneNumberConfirmed],
                [TwoFactorEnabled], [LockoutEnabled], [AccessFailedCount])
            VALUES ({id}, {email}, {normalized}, {email}, {normalized},
                CAST(0 AS bit), {name}, CAST(1 AS bit), SYSDATETIMEOFFSET(), {stamp}, CAST(0 AS bit),
                CAST(0 AS bit), CAST(1 AS bit), 0);
            INSERT INTO [AspNetUserRoles] ([UserId], [RoleId]) VALUES ({id}, {roleId});
            """);
        return id;
    }
}
