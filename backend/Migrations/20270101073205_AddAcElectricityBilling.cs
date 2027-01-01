using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAcElectricityBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HasAcMeter",
                table: "Units",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "LastAcMeterReading",
                table: "Units",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "AcBillBreakdown",
                table: "RentInvoices",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AcElectricityRatePerUnit",
                table: "PropertyPaymentSettings",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "AcMeterReadings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    RoomId = table.Column<int>(type: "integer", nullable: false),
                    ReadingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PreviousReading = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    CurrentReading = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    ConsumedUnits = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    RatePerUnit = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    TotalBillAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    ReadingType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RecordedByUserId = table.Column<int>(type: "integer", nullable: false),
                    RecordedByUserName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcMeterReadings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcMeterReadings_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AcMeterReadings_Units_RoomId",
                        column: x => x.RoomId,
                        principalTable: "Units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AcMeterReadings_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AcMeterReadings_PgOwnerId_PropertyId_RoomId_ReadingDate",
                table: "AcMeterReadings",
                columns: new[] { "PgOwnerId", "PropertyId", "RoomId", "ReadingDate" });

            migrationBuilder.CreateIndex(
                name: "IX_AcMeterReadings_PropertyId",
                table: "AcMeterReadings",
                column: "PropertyId");

            migrationBuilder.CreateIndex(
                name: "IX_AcMeterReadings_RoomId",
                table: "AcMeterReadings",
                column: "RoomId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcMeterReadings");

            migrationBuilder.DropColumn(
                name: "HasAcMeter",
                table: "Units");

            migrationBuilder.DropColumn(
                name: "LastAcMeterReading",
                table: "Units");

            migrationBuilder.DropColumn(
                name: "AcBillBreakdown",
                table: "RentInvoices");

            migrationBuilder.DropColumn(
                name: "AcElectricityRatePerUnit",
                table: "PropertyPaymentSettings");
        }
    }
}
