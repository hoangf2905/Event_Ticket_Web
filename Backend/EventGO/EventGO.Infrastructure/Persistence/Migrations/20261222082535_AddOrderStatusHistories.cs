using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventGO.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderStatusHistories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OrderStatusHistories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromStatus = table.Column<int>(type: "int", nullable: true),
                    ToStatus = table.Column<int>(type: "int", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderStatusHistories", x => x.Id);
                    table.CheckConstraint("CK_OrderStatusHistories_FromStatus", "[FromStatus] IS NULL OR [FromStatus] IN (0, 1, 2, 3, 4)");
                    table.CheckConstraint("CK_OrderStatusHistories_ToStatus", "[ToStatus] IN (0, 1, 2, 3, 4)");
                    table.ForeignKey(
                        name: "FK_OrderStatusHistories_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderStatusHistories_OrderId_ChangedAt",
                table: "OrderStatusHistories",
                columns: new[] { "OrderId", "ChangedAt" });

            // Bổ sung lịch sử cho đơn đã có: chỉ các mốc có thời điểm thật
            // (tạo đơn, thanh toán). Không bịa thời điểm cho Cancelled,
            // Expired hay Refunded.
            migrationBuilder.Sql(
                """
                INSERT INTO [OrderStatusHistories] ([Id], [OrderId], [FromStatus], [ToStatus], [ChangedAt])
                SELECT NEWID(), [Id], NULL, 0, [CreatedAt]
                FROM [Orders];

                INSERT INTO [OrderStatusHistories] ([Id], [OrderId], [FromStatus], [ToStatus], [ChangedAt])
                SELECT NEWID(), [Id], 0, 1, [PaidAt]
                FROM [Orders]
                WHERE [PaidAt] IS NOT NULL AND [Status] IN (1, 4);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderStatusHistories");
        }
    }
}
