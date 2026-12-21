using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventGO.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// BR13: chỉ Ban tổ chức (do Admin duyệt) được tạo và quản lý sự kiện. Trước
    /// quy trình này, Khách hàng tạo sự kiện là tự có tổ chức cá nhân. Để họ không
    /// mất quyền quản lý sự kiện đang có, mọi Khách hàng đang là Owner/Manager còn
    /// hoạt động của một tổ chức được nâng lên Ban tổ chức (một vai duy nhất, BR12),
    /// mỗi người một dòng nhật ký do "Hệ thống" thực hiện (ActorUserId = NULL).
    /// </summary>
    public partial class UpgradeExistingOrganizers : Migration
    {
        internal const string UpgradeReason =
            "Nâng vai tự động: đã quản lý tổ chức trước khi có quy trình duyệt Ban tổ chức (BR13).";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "ActorUserId",
                table: "AdminAuditLogs",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            // Chỉ người có đúng một vai hệ thống là Customer; Owner = 1, Manager = 2.
            migrationBuilder.Sql(
                $$"""
                DECLARE @CustomerRoleId uniqueidentifier =
                    (SELECT [Id] FROM [AspNetRoles] WHERE [NormalizedName] = N'CUSTOMER');
                DECLARE @OrganizerRoleId uniqueidentifier =
                    (SELECT [Id] FROM [AspNetRoles] WHERE [NormalizedName] = N'ORGANIZER');

                IF @CustomerRoleId IS NOT NULL AND @OrganizerRoleId IS NOT NULL
                BEGIN
                    DECLARE @Upgraded TABLE ([UserId] uniqueidentifier NOT NULL PRIMARY KEY);

                    INSERT INTO @Upgraded ([UserId])
                    SELECT DISTINCT [ur].[UserId]
                    FROM [AspNetUserRoles] AS [ur]
                    INNER JOIN [OrganizationMembers] AS [m] ON [m].[UserId] = [ur].[UserId]
                    WHERE [ur].[RoleId] = @CustomerRoleId
                      AND [m].[IsActive] = 1
                      AND [m].[Role] IN (1, 2)
                      AND NOT EXISTS (
                          SELECT 1
                          FROM [AspNetUserRoles] AS [other]
                          INNER JOIN [AspNetRoles] AS [r] ON [r].[Id] = [other].[RoleId]
                          WHERE [other].[UserId] = [ur].[UserId]
                            AND [r].[NormalizedName] IN (N'ORGANIZER', N'PLATFORMADMIN'));

                    DELETE [ur]
                    FROM [AspNetUserRoles] AS [ur]
                    INNER JOIN @Upgraded AS [u] ON [u].[UserId] = [ur].[UserId]
                    WHERE [ur].[RoleId] = @CustomerRoleId;

                    INSERT INTO [AspNetUserRoles] ([UserId], [RoleId])
                    SELECT [UserId], @OrganizerRoleId FROM @Upgraded;

                    INSERT INTO [AdminAuditLogs]
                        ([Id], [ActorUserId], [Action], [TargetType], [TargetId],
                         [BeforeJson], [AfterJson], [Reason], [IpAddress], [CorrelationId], [CreatedAt])
                    SELECT NEWID(), NULL, N'user.assign-role', N'User',
                           LOWER(CONVERT(nvarchar(36), [UserId])),
                           N'{"roles":["Customer"]}', N'{"roles":["Organizer"]}',
                           N'{{UpgradeReason}}', NULL, NULL, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')
                    FROM @Upgraded;
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Không hạ vai lại: tài khoản đã được dùng như Ban tổ chức. Chỉ bỏ các
            // dòng nhật ký hệ thống để cột ActorUserId trở lại NOT NULL.
            // Lưu ý: Down rồi Up lại thì không còn ai để nâng vai (họ đã là Organizer),
            // nên các dòng nhật ký nâng vai bị xóa ở đây không được tạo lại.
            migrationBuilder.Sql(
                $"""
                DELETE FROM [AdminAuditLogs]
                WHERE [ActorUserId] IS NULL
                  AND [Action] = N'user.assign-role'
                  AND [Reason] = N'{UpgradeReason}';
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "ActorUserId",
                table: "AdminAuditLogs",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);
        }
    }
}
