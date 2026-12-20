using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventGO.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEventPausedAndHiddenStatuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Events_Status",
                table: "Events");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EventApprovalHistories_FromStatus",
                table: "EventApprovalHistories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EventApprovalHistories_ToStatus",
                table: "EventApprovalHistories");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Events_Status",
                table: "Events",
                sql: "[Status] IN (0, 1, 2, 3, 4, 5, 6, 7, 8)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EventApprovalHistories_FromStatus",
                table: "EventApprovalHistories",
                sql: "[FromStatus] IN (0, 1, 2, 3, 4, 5, 6, 7, 8)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EventApprovalHistories_ToStatus",
                table: "EventApprovalHistories",
                sql: "[ToStatus] IN (0, 1, 2, 3, 4, 5, 6, 7, 8)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Events_Status",
                table: "Events");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EventApprovalHistories_FromStatus",
                table: "EventApprovalHistories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EventApprovalHistories_ToStatus",
                table: "EventApprovalHistories");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Events_Status",
                table: "Events",
                sql: "[Status] IN (0, 1, 2, 3, 4, 5, 6)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EventApprovalHistories_FromStatus",
                table: "EventApprovalHistories",
                sql: "[FromStatus] IN (0, 1, 2, 3, 4, 5, 6)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EventApprovalHistories_ToStatus",
                table: "EventApprovalHistories",
                sql: "[ToStatus] IN (0, 1, 2, 3, 4, 5, 6)");
        }
    }
}
