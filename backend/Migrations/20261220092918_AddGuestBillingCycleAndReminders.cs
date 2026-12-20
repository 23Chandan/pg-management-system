using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddGuestBillingCycleAndReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BillingCycleType",
                table: "GuestStays",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Anniversary");

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueDayReminderSentForDueDate",
                table: "GuestStays",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "InitialProrataAmount",
                table: "GuestStays",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InitialProrataDays",
                table: "GuestStays",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "NextDueDate",
                table: "GuestStays",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<DateOnly>(
                name: "PreDueReminderSentForDueDate",
                table: "GuestStays",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BillingCycleType",
                table: "GuestOnboardingInvites",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Anniversary");

            migrationBuilder.AddColumn<decimal>(
                name: "InitialProrataAmount",
                table: "GuestOnboardingInvites",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InitialProrataDays",
                table: "GuestOnboardingInvites",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "NextDueDate",
                table: "GuestOnboardingInvites",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BillingCycleType",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "DueDayReminderSentForDueDate",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "InitialProrataAmount",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "InitialProrataDays",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "NextDueDate",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "PreDueReminderSentForDueDate",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "BillingCycleType",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "InitialProrataAmount",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "InitialProrataDays",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "NextDueDate",
                table: "GuestOnboardingInvites");
        }
    }
}
