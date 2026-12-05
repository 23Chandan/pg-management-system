using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class RoomFacilitiesAndTwoModeOnboarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "SecurityDeposit",
                table: "Rooms",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2);

            migrationBuilder.AddColumn<bool>(
                name: "HasAttachedBathroom",
                table: "Rooms",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsAc",
                table: "Rooms",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "EmergencyContactName",
                table: "GuestStays",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmergencyContactPhone",
                table: "GuestStays",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Gender",
                table: "GuestStays",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdProofType",
                table: "GuestStays",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InitialPaymentOption",
                table: "GuestStays",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "RentAndDeposit");

            migrationBuilder.AddColumn<string>(
                name: "OccupationOrCollege",
                table: "GuestStays",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PermanentAddress",
                table: "GuestStays",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GuestOnboardingInvites",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    RoomId = table.Column<int>(type: "integer", nullable: false),
                    BedId = table.Column<int>(type: "integer", nullable: false),
                    GuestName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    WhatsAppNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AgreedMonthlyRent = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    SecurityDepositAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    InitialPaymentOption = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    OnboardingToken = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OnboardingStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CheckInDate = table.Column<DateOnly>(type: "date", nullable: false),
                    GuestStayId = table.Column<int>(type: "integer", nullable: true),
                    InitialInvoiceId = table.Column<int>(type: "integer", nullable: true),
                    CheckoutPaymentUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GuestOnboardingInvites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GuestOnboardingInvites_Beds_BedId",
                        column: x => x.BedId,
                        principalTable: "Beds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GuestOnboardingInvites_GuestStays_GuestStayId",
                        column: x => x.GuestStayId,
                        principalTable: "GuestStays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GuestOnboardingInvites_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GuestOnboardingInvites_RentInvoices_InitialInvoiceId",
                        column: x => x.InitialInvoiceId,
                        principalTable: "RentInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GuestOnboardingInvites_Rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "Rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GuestOnboardingInvites_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_BedId",
                table: "GuestOnboardingInvites",
                column: "BedId");

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_GuestStayId",
                table: "GuestOnboardingInvites",
                column: "GuestStayId");

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_InitialInvoiceId",
                table: "GuestOnboardingInvites",
                column: "InitialInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_OnboardingToken",
                table: "GuestOnboardingInvites",
                column: "OnboardingToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_PgOwnerId_PropertyId_OnboardingStatus",
                table: "GuestOnboardingInvites",
                columns: new[] { "PgOwnerId", "PropertyId", "OnboardingStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_PropertyId",
                table: "GuestOnboardingInvites",
                column: "PropertyId");

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_RoomId",
                table: "GuestOnboardingInvites",
                column: "RoomId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "HasAttachedBathroom",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "IsAc",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "EmergencyContactName",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "EmergencyContactPhone",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "Gender",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "IdProofType",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "InitialPaymentOption",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "OccupationOrCollege",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "PermanentAddress",
                table: "GuestStays");

            migrationBuilder.AlterColumn<decimal>(
                name: "SecurityDeposit",
                table: "Rooms",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2,
                oldNullable: true);
        }
    }
}
