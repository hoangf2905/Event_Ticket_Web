using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventGO.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StaffAssignmentByUser : Migration
    {
        /// <summary>
        /// UC20: phân công gắn với tài khoản Nhân viên check-in thay vì thành viên tổ chức.
        /// Dữ liệu cũ được giữ: mỗi phân công chuyển sang tài khoản (UserId) của thành viên
        /// đã được phân công. CheckIns vẫn trỏ tới cùng bản ghi phân công.
        /// </summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EventStaffAssignments_OrganizationMembers_OrganizationMemberId",
                table: "EventStaffAssignments");

            migrationBuilder.RenameColumn(
                name: "OrganizationMemberId",
                table: "EventStaffAssignments",
                newName: "StaffUserId");

            // Đổi Id thành viên tổ chức sang Id tài khoản của thành viên đó.
            migrationBuilder.Sql(
                """
                UPDATE a
                SET a.[StaffUserId] = m.[UserId]
                FROM [EventStaffAssignments] AS a
                INNER JOIN [OrganizationMembers] AS m ON m.[Id] = a.[StaffUserId];
                """);

            migrationBuilder.RenameIndex(
                name: "IX_EventStaffAssignments_OrganizationMemberId",
                table: "EventStaffAssignments",
                newName: "IX_EventStaffAssignments_StaffUserId");

            migrationBuilder.RenameIndex(
                name: "IX_EventStaffAssignments_EventId_OrganizationMemberId",
                table: "EventStaffAssignments",
                newName: "IX_EventStaffAssignments_EventId_StaffUserId");

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "EventStaffAssignments",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_EventStaffAssignments_AspNetUsers_StaffUserId",
                table: "EventStaffAssignments",
                column: "StaffUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id");
        }

        /// <summary>
        /// Trả phân công về thành viên tổ chức sở hữu sự kiện. Phân công của tài khoản
        /// không phải thành viên tổ chức đó (Nhân viên check-in do Admin cấp) không có
        /// chỗ trong mô hình cũ: dừng lại và báo lỗi thay vì xóa dữ liệu soát vé.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EventStaffAssignments_AspNetUsers_StaffUserId",
                table: "EventStaffAssignments");

            migrationBuilder.Sql(
                """
                IF EXISTS (
                    SELECT 1
                    FROM [EventStaffAssignments] AS a
                    INNER JOIN [Events] AS e ON e.[Id] = a.[EventId]
                    WHERE NOT EXISTS (
                        SELECT 1 FROM [OrganizationMembers] AS m
                        WHERE m.[UserId] = a.[StaffUserId]
                          AND m.[OrganizationId] = e.[OrganizationId]))
                    THROW 50001, N'Có phân công của tài khoản không thuộc tổ chức sở hữu sự kiện; không thể quay về mô hình phân công theo thành viên.', 1;

                UPDATE a
                SET a.[StaffUserId] = m.[Id]
                FROM [EventStaffAssignments] AS a
                INNER JOIN [Events] AS e ON e.[Id] = a.[EventId]
                INNER JOIN [OrganizationMembers] AS m
                    ON m.[UserId] = a.[StaffUserId] AND m.[OrganizationId] = e.[OrganizationId];
                """);

            migrationBuilder.DropColumn(
                name: "Note",
                table: "EventStaffAssignments");

            migrationBuilder.RenameColumn(
                name: "StaffUserId",
                table: "EventStaffAssignments",
                newName: "OrganizationMemberId");

            migrationBuilder.RenameIndex(
                name: "IX_EventStaffAssignments_StaffUserId",
                table: "EventStaffAssignments",
                newName: "IX_EventStaffAssignments_OrganizationMemberId");

            migrationBuilder.RenameIndex(
                name: "IX_EventStaffAssignments_EventId_StaffUserId",
                table: "EventStaffAssignments",
                newName: "IX_EventStaffAssignments_EventId_OrganizationMemberId");

            migrationBuilder.AddForeignKey(
                name: "FK_EventStaffAssignments_OrganizationMembers_OrganizationMemberId",
                table: "EventStaffAssignments",
                column: "OrganizationMemberId",
                principalTable: "OrganizationMembers",
                principalColumn: "Id");
        }
    }
}
