using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddOnboardingPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PaymentMode",
                table: "AdvanceBookings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Cash");

            migrationBuilder.CreateTable(
                name: "OnboardingPayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    PaymentType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    AdvanceBookingId = table.Column<int>(type: "integer", nullable: true),
                    GuestStayId = table.Column<int>(type: "integer", nullable: true),
                    GuestUserId = table.Column<int>(type: "integer", nullable: true),
                    GuestName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    GuestPhone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    GuestEmail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RoomNumber = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    BedLabel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    PaymentMode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PaymentStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CashfreeLinkId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CashfreeCfLinkId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PaymentLink = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TransactionId = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    PaidDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OnboardingPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OnboardingPayments_AdvanceBookings_AdvanceBookingId",
                        column: x => x.AdvanceBookingId,
                        principalTable: "AdvanceBookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OnboardingPayments_GuestStays_GuestStayId",
                        column: x => x.GuestStayId,
                        principalTable: "GuestStays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OnboardingPayments_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OnboardingPayments_Users_GuestUserId",
                        column: x => x.GuestUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OnboardingPayments_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingPayments_AdvanceBookingId",
                table: "OnboardingPayments",
                column: "AdvanceBookingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingPayments_CashfreeLinkId",
                table: "OnboardingPayments",
                column: "CashfreeLinkId");

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingPayments_GuestStayId",
                table: "OnboardingPayments",
                column: "GuestStayId");

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingPayments_GuestUserId",
                table: "OnboardingPayments",
                column: "GuestUserId");

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingPayments_PgOwnerId_PropertyId",
                table: "OnboardingPayments",
                columns: new[] { "PgOwnerId", "PropertyId" });

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingPayments_PropertyId",
                table: "OnboardingPayments",
                column: "PropertyId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OnboardingPayments");

            migrationBuilder.DropColumn(
                name: "PaymentMode",
                table: "AdvanceBookings");
        }
    }
}
