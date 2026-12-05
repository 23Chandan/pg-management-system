using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class Phase6CommercialOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PropertyCode",
                table: "PgProperties",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ApprovalStatus",
                table: "PaymentTransactions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Approved");

            migrationBuilder.AddColumn<string>(
                name: "ProofScreenshotUrl",
                table: "PaymentTransactions",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "PaymentTransactions",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAt",
                table: "PaymentTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReviewedByUserId",
                table: "PaymentTransactions",
                type: "integer",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "BedId",
                table: "GuestStays",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<string>(
                name: "CheckoutNotes",
                table: "GuestStays",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "GuestStays",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<decimal>(
                name: "DamageDeductionAmount",
                table: "GuestStays",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DepositRefundedAmount",
                table: "GuestStays",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExpectedCheckoutDate",
                table: "GuestStays",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "NoticeGivenDate",
                table: "GuestStays",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StayStatus",
                table: "GuestStays",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.CreateTable(
                name: "ElectricityReadings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    RoomId = table.Column<int>(type: "integer", nullable: false),
                    BillingMonth = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    PreviousReading = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    CurrentReading = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    RatePerUnit = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    TotalBill = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    SplitPerTenant = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    ActiveTenantsCount = table.Column<int>(type: "integer", nullable: false),
                    RecordedByUserId = table.Column<int>(type: "integer", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ElectricityReadings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ElectricityReadings_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ElectricityReadings_Rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "Rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ElectricityReadings_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ElectricityReadings_Users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FoodMenus",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    DayOfWeek = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Breakfast = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Lunch = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Dinner = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FoodMenus", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FoodMenus_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FoodMenus_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MaintenanceComplaints",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    GuestStayId = table.Column<int>(type: "integer", nullable: true),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Category = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ResolutionNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaintenanceComplaints", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MaintenanceComplaints_GuestStays_GuestStayId",
                        column: x => x.GuestStayId,
                        principalTable: "GuestStays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MaintenanceComplaints_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MaintenanceComplaints_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PropertyExpenses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    ExpenseDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RecordedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PropertyExpenses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PropertyExpenses_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PropertyExpenses_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PropertyExpenses_Users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PropertyNotices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Content = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PropertyNotices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PropertyNotices_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PropertyNotices_Users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PropertyNotices_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StaffSalaryPayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PgOwnerId = table.Column<int>(type: "integer", nullable: false),
                    PropertyId = table.Column<int>(type: "integer", nullable: false),
                    StaffMemberId = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    AmountPaid = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    PaidDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PaymentMode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Notes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffSalaryPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StaffSalaryPayments_PgProperties_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "PgProperties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StaffSalaryPayments_Staff_StaffMemberId",
                        column: x => x.StaffMemberId,
                        principalTable: "Staff",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StaffSalaryPayments_Users_PgOwnerId",
                        column: x => x.PgOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql(@"
                UPDATE ""PgProperties""
                SET ""PropertyCode"" = 'PG-' || LPAD(""Id""::text, 4, '0')
                WHERE ""PropertyCode"" = '' OR ""PropertyCode"" IS NULL;

                UPDATE ""PaymentTransactions""
                SET ""ApprovalStatus"" = 'Approved'
                WHERE ""ApprovalStatus"" = '' OR ""ApprovalStatus"" IS NULL;

                UPDATE ""GuestStays""
                SET ""StayStatus"" = CASE WHEN ""IsActive"" THEN 'Active' ELSE 'CheckedOut' END
                WHERE ""StayStatus"" = '' OR ""StayStatus"" IS NULL;
            ");

            migrationBuilder.CreateIndex(
                name: "IX_PgProperties_PropertyCode",
                table: "PgProperties",
                column: "PropertyCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_ApprovalStatus",
                table: "PaymentTransactions",
                column: "ApprovalStatus");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_ReviewedByUserId",
                table: "PaymentTransactions",
                column: "ReviewedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GuestStays_StayStatus",
                table: "GuestStays",
                column: "StayStatus");

            migrationBuilder.CreateIndex(
                name: "IX_ElectricityReadings_PgOwnerId_PropertyId_BillingMonth",
                table: "ElectricityReadings",
                columns: new[] { "PgOwnerId", "PropertyId", "BillingMonth" });

            migrationBuilder.CreateIndex(
                name: "IX_ElectricityReadings_PropertyId",
                table: "ElectricityReadings",
                column: "PropertyId");

            migrationBuilder.CreateIndex(
                name: "IX_ElectricityReadings_RecordedByUserId",
                table: "ElectricityReadings",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ElectricityReadings_RoomId_BillingMonth",
                table: "ElectricityReadings",
                columns: new[] { "RoomId", "BillingMonth" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FoodMenus_PgOwnerId_PropertyId",
                table: "FoodMenus",
                columns: new[] { "PgOwnerId", "PropertyId" });

            migrationBuilder.CreateIndex(
                name: "IX_FoodMenus_PropertyId_DayOfWeek",
                table: "FoodMenus",
                columns: new[] { "PropertyId", "DayOfWeek" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MaintenanceComplaints_GuestStayId",
                table: "MaintenanceComplaints",
                column: "GuestStayId");

            migrationBuilder.CreateIndex(
                name: "IX_MaintenanceComplaints_PgOwnerId_PropertyId_Status",
                table: "MaintenanceComplaints",
                columns: new[] { "PgOwnerId", "PropertyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_MaintenanceComplaints_PropertyId",
                table: "MaintenanceComplaints",
                column: "PropertyId");

            migrationBuilder.CreateIndex(
                name: "IX_PropertyExpenses_PgOwnerId_PropertyId_ExpenseDate",
                table: "PropertyExpenses",
                columns: new[] { "PgOwnerId", "PropertyId", "ExpenseDate" });

            migrationBuilder.CreateIndex(
                name: "IX_PropertyExpenses_PropertyId",
                table: "PropertyExpenses",
                column: "PropertyId");

            migrationBuilder.CreateIndex(
                name: "IX_PropertyExpenses_RecordedByUserId",
                table: "PropertyExpenses",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_PropertyNotices_CreatedByUserId",
                table: "PropertyNotices",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_PropertyNotices_PgOwnerId_PropertyId_CreatedAt",
                table: "PropertyNotices",
                columns: new[] { "PgOwnerId", "PropertyId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PropertyNotices_PropertyId",
                table: "PropertyNotices",
                column: "PropertyId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffSalaryPayments_PgOwnerId_PropertyId_Month",
                table: "StaffSalaryPayments",
                columns: new[] { "PgOwnerId", "PropertyId", "Month" });

            migrationBuilder.CreateIndex(
                name: "IX_StaffSalaryPayments_PropertyId",
                table: "StaffSalaryPayments",
                column: "PropertyId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffSalaryPayments_StaffMemberId_Month",
                table: "StaffSalaryPayments",
                columns: new[] { "StaffMemberId", "Month" });

            migrationBuilder.AddForeignKey(
                name: "FK_PaymentTransactions_Users_ReviewedByUserId",
                table: "PaymentTransactions",
                column: "ReviewedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PaymentTransactions_Users_ReviewedByUserId",
                table: "PaymentTransactions");

            migrationBuilder.DropTable(
                name: "ElectricityReadings");

            migrationBuilder.DropTable(
                name: "FoodMenus");

            migrationBuilder.DropTable(
                name: "MaintenanceComplaints");

            migrationBuilder.DropTable(
                name: "PropertyExpenses");

            migrationBuilder.DropTable(
                name: "PropertyNotices");

            migrationBuilder.DropTable(
                name: "StaffSalaryPayments");

            migrationBuilder.DropIndex(
                name: "IX_PgProperties_PropertyCode",
                table: "PgProperties");

            migrationBuilder.DropIndex(
                name: "IX_PaymentTransactions_ApprovalStatus",
                table: "PaymentTransactions");

            migrationBuilder.DropIndex(
                name: "IX_PaymentTransactions_ReviewedByUserId",
                table: "PaymentTransactions");

            migrationBuilder.DropIndex(
                name: "IX_GuestStays_StayStatus",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "PropertyCode",
                table: "PgProperties");

            migrationBuilder.DropColumn(
                name: "ApprovalStatus",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ProofScreenshotUrl",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ReviewedByUserId",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "CheckoutNotes",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "DamageDeductionAmount",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "DepositRefundedAmount",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "ExpectedCheckoutDate",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "NoticeGivenDate",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "StayStatus",
                table: "GuestStays");

            migrationBuilder.AlterColumn<int>(
                name: "BedId",
                table: "GuestStays",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
