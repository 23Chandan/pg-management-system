using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPropertyPaymentSettingsAndScreenshotVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "RentInvoices",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerificationStatus",
                table: "RentInvoices",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "PaymentTransactions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ScreenshotImageUrl",
                table: "PaymentTransactions",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ScreenshotReceivedAt",
                table: "PaymentTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UtrReference",
                table: "PaymentTransactions",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerificationStatus",
                table: "PaymentTransactions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VerifiedAt",
                table: "PaymentTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VerifiedByUserId",
                table: "PaymentTransactions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "OnboardingPayments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ScreenshotImageUrl",
                table: "OnboardingPayments",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ScreenshotReceivedAt",
                table: "OnboardingPayments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UtrReference",
                table: "OnboardingPayments",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerificationStatus",
                table: "OnboardingPayments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VerifiedAt",
                table: "OnboardingPayments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VerifiedByUserId",
                table: "OnboardingPayments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "AdvanceBookings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "AdvanceBookings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "VerificationStatus",
                table: "AdvanceBookings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "PropertyPaymentSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    DepositRefundPolicy = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DepositPolicyNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EnableCashfree = table.Column<bool>(type: "boolean", nullable: false),
                    EnableDirectUpi = table.Column<bool>(type: "boolean", nullable: false),
                    EnableCash = table.Column<bool>(type: "boolean", nullable: false),
                    UpiId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    UpiMobileNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    BankAccountHolderName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    UpiQrImageUrl = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PropertyPaymentSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PropertyPaymentSettings_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PropertyPaymentSettings_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_VerificationStatus",
                table: "PaymentTransactions",
                column: "VerificationStatus");

            migrationBuilder.CreateIndex(
                name: "IX_PropertyPaymentSettings_PgOwnerId_PropertyId",
                table: "PropertyPaymentSettings",
                columns: new[] { "PgOwnerId", "PropertyId" });

            migrationBuilder.CreateIndex(
                name: "IX_PropertyPaymentSettings_PropertyId",
                table: "PropertyPaymentSettings",
                column: "PropertyId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PropertyPaymentSettings");

            migrationBuilder.DropIndex(
                name: "IX_PaymentTransactions_VerificationStatus",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "RentInvoices");

            migrationBuilder.DropColumn(
                name: "VerificationStatus",
                table: "RentInvoices");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ScreenshotImageUrl",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ScreenshotReceivedAt",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "UtrReference",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "VerificationStatus",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "VerifiedAt",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "VerifiedByUserId",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "OnboardingPayments");

            migrationBuilder.DropColumn(
                name: "ScreenshotImageUrl",
                table: "OnboardingPayments");

            migrationBuilder.DropColumn(
                name: "ScreenshotReceivedAt",
                table: "OnboardingPayments");

            migrationBuilder.DropColumn(
                name: "UtrReference",
                table: "OnboardingPayments");

            migrationBuilder.DropColumn(
                name: "VerificationStatus",
                table: "OnboardingPayments");

            migrationBuilder.DropColumn(
                name: "VerifiedAt",
                table: "OnboardingPayments");

            migrationBuilder.DropColumn(
                name: "VerifiedByUserId",
                table: "OnboardingPayments");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "AdvanceBookings");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "AdvanceBookings");

            migrationBuilder.DropColumn(
                name: "VerificationStatus",
                table: "AdvanceBookings");
        }
    }
}
