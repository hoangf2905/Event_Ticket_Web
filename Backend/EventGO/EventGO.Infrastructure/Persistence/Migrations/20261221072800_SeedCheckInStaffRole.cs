using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventGO.Infrastructure.Persistence.Migrations;

/// <summary>
/// Vai Nhân viên check-in (BR12, BR13): tài khoản do Admin cấp,
/// Ban tổ chức phân công soát vé cho từng sự kiện.
/// </summary>
[DbContext(typeof(EventGoDbContext))]
[Migration("20261221072800_SeedCheckInStaffRole")]
public sealed class SeedCheckInStaffRole : Migration
{
    private static readonly Guid CheckInStaffRoleId =
        new("5e2d8c41-7a3b-4f60-9b1e-2c4d6f8a0b13");

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            $"""
            IF NOT EXISTS (
                SELECT 1 FROM [AspNetRoles]
                WHERE [NormalizedName] = N'CHECKINSTAFF')
            BEGIN
                INSERT INTO [AspNetRoles]
                    ([Id], [Name], [NormalizedName], [ConcurrencyStamp])
                VALUES
                    ('{CheckInStaffRoleId}', N'CheckInStaff', N'CHECKINSTAFF',
                     N'9d3b7e2f-6a1c-4b8d-a5e0-1f2c3d4e5b6a');
            END;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Chỉ xóa khi chưa có tài khoản nào mang vai này.
        migrationBuilder.Sql(
            $"""
            DELETE FROM [AspNetRoles]
            WHERE [Id] = '{CheckInStaffRoleId}'
              AND NOT EXISTS (
                  SELECT 1 FROM [AspNetUserRoles]
                  WHERE [RoleId] = [AspNetRoles].[Id]);
            """);
    }
}
