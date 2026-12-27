using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contoso.Support.Migrations.SqlServer.Orders.Migrations
{
    /// <inheritdoc />
    public partial class RestrictDeleteByDefault : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OrderComment_Order_OrderId",
                schema: "Orders",
                table: "OrderComment");

            migrationBuilder.AddForeignKey(
                name: "FK_OrderComment_Order_OrderId",
                schema: "Orders",
                table: "OrderComment",
                column: "OrderId",
                principalSchema: "Orders",
                principalTable: "Order",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OrderComment_Order_OrderId",
                schema: "Orders",
                table: "OrderComment");

            migrationBuilder.AddForeignKey(
                name: "FK_OrderComment_Order_OrderId",
                schema: "Orders",
                table: "OrderComment",
                column: "OrderId",
                principalSchema: "Orders",
                principalTable: "Order",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
