using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contoso.Support.Migrations.SqlServer.Orders.Migrations
{
    /// <inheritdoc />
    public partial class CommonV1166TenantIsDeletedIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderComment_TenantId",
                schema: "Orders",
                table: "OrderComment");

            migrationBuilder.DropIndex(
                name: "IX_Order_TenantId",
                schema: "Orders",
                table: "Order");

            migrationBuilder.CreateIndex(
                name: "IX_OrderComment_TenantId_IsDeleted",
                schema: "Orders",
                table: "OrderComment",
                columns: new[] { "TenantId", "IsDeleted" });

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId_IsDeleted",
                schema: "Orders",
                table: "Order",
                columns: new[] { "TenantId", "IsDeleted" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderComment_TenantId_IsDeleted",
                schema: "Orders",
                table: "OrderComment");

            migrationBuilder.DropIndex(
                name: "IX_Order_TenantId_IsDeleted",
                schema: "Orders",
                table: "Order");

            migrationBuilder.CreateIndex(
                name: "IX_OrderComment_TenantId",
                schema: "Orders",
                table: "OrderComment",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Order_TenantId",
                schema: "Orders",
                table: "Order",
                column: "TenantId");
        }
    }
}
