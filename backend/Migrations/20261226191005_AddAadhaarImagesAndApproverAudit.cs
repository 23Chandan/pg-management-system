using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAadhaarImagesAndApproverAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApprovedByUserName",
                table: "PaymentTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovedByUserName",
                table: "OnboardingPayments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AadhaarBackContentType",
                table: "GuestStays",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "AadhaarBackImageData",
                table: "GuestStays",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AadhaarFrontContentType",
                table: "GuestStays",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "AadhaarFrontImageData",
                table: "GuestStays",
                type: "bytea",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApprovedByUserName",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ApprovedByUserName",
                table: "OnboardingPayments");

            migrationBuilder.DropColumn(
                name: "AadhaarBackContentType",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "AadhaarBackImageData",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "AadhaarFrontContentType",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "AadhaarFrontImageData",
                table: "GuestStays");
        }
    }
}
