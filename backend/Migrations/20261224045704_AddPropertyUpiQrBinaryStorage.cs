using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPropertyUpiQrBinaryStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "UpiQrContentType",
                table: "PropertyPaymentSettings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "UpiQrImageData",
                table: "PropertyPaymentSettings",
                type: "bytea",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UpiQrContentType",
                table: "PropertyPaymentSettings");

            migrationBuilder.DropColumn(
                name: "UpiQrImageData",
                table: "PropertyPaymentSettings");
        }
    }
}
