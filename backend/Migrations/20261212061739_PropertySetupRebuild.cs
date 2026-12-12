using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class PropertySetupRebuild : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Beds_Rooms_RoomId",
                table: "Beds");

            migrationBuilder.DropForeignKey(
                name: "FK_ElectricityReadings_Rooms_RoomId",
                table: "ElectricityReadings");

            migrationBuilder.DropForeignKey(
                name: "FK_GuestOnboardingInvites_Rooms_RoomId",
                table: "GuestOnboardingInvites");

            migrationBuilder.AddColumn<string>(
                name: "PgType",
                table: "PgProperties",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Co-living");

            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyRent",
                table: "Beds",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "Amenities",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IsPredefined = table.Column<bool>(type: "boolean", nullable: false),
                    OwnerId = table.Column<int>(type: "integer", nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Amenities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Amenities_Users_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Floors",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    Level = table.Column<int>(type: "integer", nullable: false),
                    Label = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Floors", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Floors_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Floors_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PropertyAmenities",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    AmenityId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PropertyAmenities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PropertyAmenities_Amenities_AmenityId",
                        column: x => x.AmenityId,
                        principalTable: "Amenities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PropertyAmenities_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PropertyAmenities_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Units",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    FloorId = table.Column<int>(type: "integer", nullable: false),
                    Type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    HasBeds = table.Column<bool>(type: "boolean", nullable: false),
                    IsAc = table.Column<bool>(type: "boolean", nullable: false),
                    HasAttachedBathroom = table.Column<bool>(type: "boolean", nullable: false),
                    HasBalcony = table.Column<bool>(type: "boolean", nullable: false),
                    SecurityDeposit = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Units", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Units_Floors_FloorId",
                        column: x => x.FloorId,
                        principalTable: "Floors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Units_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Units_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "Amenities",
                columns: new[] { "Id", "Category", "IsPredefined", "Key", "Name", "OwnerId", "SortOrder" },
                values: new object[,]
                {
                    { 1, "Utilities", true, "wifi", "Wi-Fi", null, 1 },
                    { 2, "Utilities", true, "ro_drinking_water", "RO drinking water", null, 2 },
                    { 3, "Utilities", true, "hot_water", "Hot water", null, 3 },
                    { 4, "Utilities", true, "water_24x7", "24x7 water supply", null, 4 },
                    { 5, "Utilities", true, "power_backup", "Power backup", null, 5 },
                    { 6, "Utilities", true, "electricity_included", "Electricity included", null, 6 },
                    { 7, "Services", true, "food_included", "Food included", null, 7 },
                    { 8, "Services", true, "housekeeping", "Housekeeping", null, 8 },
                    { 9, "Services", true, "laundry", "Laundry", null, 9 },
                    { 10, "Services", true, "washing_machine", "Washing machine", null, 10 },
                    { 11, "Services", true, "refrigerator", "Refrigerator", null, 11 },
                    { 12, "Services", true, "common_kitchen", "Common kitchen", null, 12 },
                    { 13, "ParkingAndSafety", true, "two_wheeler_parking", "Two-wheeler parking", null, 13 },
                    { 14, "ParkingAndSafety", true, "car_parking", "Car parking", null, 14 },
                    { 15, "ParkingAndSafety", true, "cctv", "CCTV", null, 15 },
                    { 16, "ParkingAndSafety", true, "security_guard", "Security guard", null, 16 },
                    { 17, "ParkingAndSafety", true, "lift", "Lift", null, 17 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Amenities_Key",
                table: "Amenities",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Amenities_OwnerId_Name",
                table: "Amenities",
                columns: new[] { "OwnerId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_Floors_PgOwnerId_PropertyId",
                table: "Floors",
                columns: new[] { "PgOwnerId", "PropertyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Floors_PropertyId_Level",
                table: "Floors",
                columns: new[] { "PropertyId", "Level" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PropertyAmenities_AmenityId",
                table: "PropertyAmenities",
                column: "AmenityId");

            migrationBuilder.CreateIndex(
                name: "IX_PropertyAmenities_PgOwnerId_PropertyId",
                table: "PropertyAmenities",
                columns: new[] { "PgOwnerId", "PropertyId" });

            migrationBuilder.CreateIndex(
                name: "IX_PropertyAmenities_PropertyId_AmenityId",
                table: "PropertyAmenities",
                columns: new[] { "PropertyId", "AmenityId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Units_FloorId",
                table: "Units",
                column: "FloorId");

            migrationBuilder.CreateIndex(
                name: "IX_Units_PgOwnerId_PropertyId_FloorId",
                table: "Units",
                columns: new[] { "PgOwnerId", "PropertyId", "FloorId" });

            migrationBuilder.CreateIndex(
                name: "IX_Units_PropertyId_Name",
                table: "Units",
                columns: new[] { "PropertyId", "Name" },
                unique: true);

            migrationBuilder.Sql(@"
                INSERT INTO ""Floors"" (""PgOwnerId"", ""PropertyId"", ""Level"", ""Label"")
                SELECT DISTINCT r.""PgOwnerId"", r.""PropertyId"", r.""Floor"",
                    CASE
                        WHEN r.""Floor"" = 0 THEN 'Ground'
                        WHEN r.""Floor"" < 0 THEN 'Basement ' || ABS(r.""Floor"")::text
                        ELSE 'Floor ' || r.""Floor""::text
                    END
                FROM ""Rooms"" r;

                INSERT INTO ""Units"" (""Id"", ""PgOwnerId"", ""PropertyId"", ""FloorId"", ""Type"", ""Name"", ""HasBeds"", ""IsAc"", ""HasAttachedBathroom"", ""HasBalcony"", ""SecurityDeposit"")
                OVERRIDING SYSTEM VALUE
                SELECT r.""Id"", r.""PgOwnerId"", r.""PropertyId"", f.""Id"", 'Room', r.""RoomNumber"", TRUE, r.""IsAc"", r.""HasAttachedBathroom"", FALSE, r.""SecurityDeposit""
                FROM ""Rooms"" r
                INNER JOIN ""Floors"" f ON f.""PropertyId"" = r.""PropertyId"" AND f.""Level"" = r.""Floor"";

                SELECT setval(pg_get_serial_sequence('""Units""', 'Id'), COALESCE((SELECT MAX(""Id"") FROM ""Units""), 1), (SELECT EXISTS (SELECT 1 FROM ""Units"")));

                UPDATE ""Beds"" b
                SET ""MonthlyRent"" = r.""BaseRent"",
                    ""Status"" = CASE WHEN b.""Status"" = 'Available' THEN 'Vacant' ELSE b.""Status"" END
                FROM ""Rooms"" r
                WHERE b.""RoomId"" = r.""Id"";
            ");

            migrationBuilder.RenameColumn(
                name: "RoomId",
                table: "GuestOnboardingInvites",
                newName: "UnitId");

            migrationBuilder.RenameIndex(
                name: "IX_GuestOnboardingInvites_RoomId",
                table: "GuestOnboardingInvites",
                newName: "IX_GuestOnboardingInvites_UnitId");

            migrationBuilder.RenameColumn(
                name: "RoomId",
                table: "ElectricityReadings",
                newName: "UnitId");

            migrationBuilder.RenameIndex(
                name: "IX_ElectricityReadings_RoomId_BillingMonth",
                table: "ElectricityReadings",
                newName: "IX_ElectricityReadings_UnitId_BillingMonth");

            migrationBuilder.RenameColumn(
                name: "RoomId",
                table: "Beds",
                newName: "UnitId");

            migrationBuilder.RenameIndex(
                name: "IX_Beds_RoomId_BedLabel",
                table: "Beds",
                newName: "IX_Beds_UnitId_BedLabel");

            migrationBuilder.DropTable(
                name: "Rooms");

            migrationBuilder.AddForeignKey(
                name: "FK_Beds_Units_UnitId",
                table: "Beds",
                column: "UnitId",
                principalTable: "Units",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ElectricityReadings_Units_UnitId",
                table: "ElectricityReadings",
                column: "UnitId",
                principalTable: "Units",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_GuestOnboardingInvites_Units_UnitId",
                table: "GuestOnboardingInvites",
                column: "UnitId",
                principalTable: "Units",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Beds_Units_UnitId",
                table: "Beds");

            migrationBuilder.DropForeignKey(
                name: "FK_ElectricityReadings_Units_UnitId",
                table: "ElectricityReadings");

            migrationBuilder.DropForeignKey(
                name: "FK_GuestOnboardingInvites_Units_UnitId",
                table: "GuestOnboardingInvites");

            migrationBuilder.RenameColumn(
                name: "UnitId",
                table: "GuestOnboardingInvites",
                newName: "RoomId");

            migrationBuilder.RenameIndex(
                name: "IX_GuestOnboardingInvites_UnitId",
                table: "GuestOnboardingInvites",
                newName: "IX_GuestOnboardingInvites_RoomId");

            migrationBuilder.RenameColumn(
                name: "UnitId",
                table: "ElectricityReadings",
                newName: "RoomId");

            migrationBuilder.RenameIndex(
                name: "IX_ElectricityReadings_UnitId_BillingMonth",
                table: "ElectricityReadings",
                newName: "IX_ElectricityReadings_RoomId_BillingMonth");

            migrationBuilder.RenameColumn(
                name: "UnitId",
                table: "Beds",
                newName: "RoomId");

            migrationBuilder.RenameIndex(
                name: "IX_Beds_UnitId_BedLabel",
                table: "Beds",
                newName: "IX_Beds_RoomId_BedLabel");

            migrationBuilder.CreateTable(
                name: "Rooms",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    BaseRent = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Floor = table.Column<int>(type: "integer", nullable: false),
                    HasAttachedBathroom = table.Column<bool>(type: "boolean", nullable: false),
                    IsAc = table.Column<bool>(type: "boolean", nullable: false),
                    RoomNumber = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SecurityDeposit = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    SharingType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rooms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Rooms_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Rooms_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_PgOwnerId_PropertyId",
                table: "Rooms",
                columns: new[] { "PgOwnerId", "PropertyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_PropertyId_RoomNumber",
                table: "Rooms",
                columns: new[] { "PropertyId", "RoomNumber" },
                unique: true);

            migrationBuilder.Sql(@"
                INSERT INTO ""Rooms"" (""Id"", ""PgOwnerId"", ""PropertyId"", ""RoomNumber"", ""Floor"", ""SharingType"", ""BaseRent"", ""SecurityDeposit"", ""IsAc"", ""HasAttachedBathroom"")
                OVERRIDING SYSTEM VALUE
                SELECT u.""Id"", u.""PgOwnerId"", u.""PropertyId"", u.""Name"", f.""Level"",
                    CASE COUNT(b.""Id"")
                        WHEN 0 THEN 'Common Area'
                        WHEN 1 THEN 'Single'
                        WHEN 2 THEN 'Double'
                        WHEN 3 THEN 'Triple'
                        ELSE COUNT(b.""Id"")::text || '-Sharing'
                    END,
                    COALESCE(MIN(b.""MonthlyRent""), 0),
                    u.""SecurityDeposit"",
                    u.""IsAc"",
                    u.""HasAttachedBathroom""
                FROM ""Units"" u
                INNER JOIN ""Floors"" f ON f.""Id"" = u.""FloorId""
                LEFT JOIN ""Beds"" b ON b.""RoomId"" = u.""Id""
                GROUP BY u.""Id"", u.""PgOwnerId"", u.""PropertyId"", u.""Name"", f.""Level"", u.""SecurityDeposit"", u.""IsAc"", u.""HasAttachedBathroom"";

                SELECT setval(pg_get_serial_sequence('""Rooms""', 'Id'), COALESCE((SELECT MAX(""Id"") FROM ""Rooms""), 1), (SELECT EXISTS (SELECT 1 FROM ""Rooms"")));

                UPDATE ""Beds"" SET ""Status"" = 'Available' WHERE ""Status"" = 'Vacant';
            ");

            migrationBuilder.DropTable(
                name: "PropertyAmenities");

            migrationBuilder.DropTable(
                name: "Units");

            migrationBuilder.DropTable(
                name: "Amenities");

            migrationBuilder.DropTable(
                name: "Floors");

            migrationBuilder.DropColumn(
                name: "PgType",
                table: "PgProperties");

            migrationBuilder.DropColumn(
                name: "MonthlyRent",
                table: "Beds");

            migrationBuilder.AddForeignKey(
                name: "FK_Beds_Rooms_RoomId",
                table: "Beds",
                column: "RoomId",
                principalTable: "Rooms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ElectricityReadings_Rooms_RoomId",
                table: "ElectricityReadings",
                column: "RoomId",
                principalTable: "Rooms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_GuestOnboardingInvites_Rooms_RoomId",
                table: "GuestOnboardingInvites",
                column: "RoomId",
                principalTable: "Rooms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
