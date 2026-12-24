using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddDbScreenshotStorageAndPhoneNormalization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GuestPhoneNormalized",
                table: "PaymentTransactions",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScreenshotContentType",
                table: "PaymentTransactions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "ScreenshotImageData",
                table: "PaymentTransactions",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GuestPhoneNormalized",
                table: "OnboardingPayments",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScreenshotContentType",
                table: "OnboardingPayments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "ScreenshotImageData",
                table: "OnboardingPayments",
                type: "bytea",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GuestPhoneNormalized",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ScreenshotContentType",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ScreenshotImageData",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "GuestPhoneNormalized",
                table: "OnboardingPayments");

            migrationBuilder.DropColumn(
                name: "ScreenshotContentType",
                table: "OnboardingPayments");

            migrationBuilder.DropColumn(
                name: "ScreenshotImageData",
                table: "OnboardingPayments");
        }
    }
}
