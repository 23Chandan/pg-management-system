using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddInvoiceGatewayOrderId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GatewayOrderId",
                table: "RentInvoices",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RentInvoices_GatewayOrderId",
                table: "RentInvoices",
                column: "GatewayOrderId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RentInvoices_GatewayOrderId",
                table: "RentInvoices");

            migrationBuilder.DropColumn(
                name: "GatewayOrderId",
                table: "RentInvoices");
        }
    }
}
