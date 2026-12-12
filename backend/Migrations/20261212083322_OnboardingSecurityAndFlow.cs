using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class OnboardingSecurityAndFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_Email",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_GuestOnboardingInvites_BedId",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropIndex(
                name: "IX_GuestOnboardingInvites_OnboardingToken",
                table: "GuestOnboardingInvites");

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "Users",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.AddColumn<int>(
                name: "OtpAttempts",
                table: "Users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "OtpCodeHash",
                table: "Users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OtpExpiresAtUtc",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CashfreeAppId",
                table: "PgProperties",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CashfreeSecretKey",
                table: "PgProperties",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CashfreeWebhookSecret",
                table: "PgProperties",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HouseRules",
                table: "PgProperties",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdProofFileKey",
                table: "GuestStays",
                type: "character varying(260)",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdProofLast4",
                table: "GuestStays",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "OnboardingToken",
                table: "GuestOnboardingInvites",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AddColumn<bool>(
                name: "AcceptedHouseRules",
                table: "GuestOnboardingInvites",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "AcceptedHouseRulesAtUtc",
                table: "GuestOnboardingInvites",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAtUtc",
                table: "GuestOnboardingInvites",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DetailsSubmittedAtUtc",
                table: "GuestOnboardingInvites",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiredAtUtc",
                table: "GuestOnboardingInvites",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiresAtUtc",
                table: "GuestOnboardingInvites",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<string>(
                name: "GatewayOrderId",
                table: "GuestOnboardingInvites",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GuestEmail",
                table: "GuestOnboardingInvites",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OpenedAtUtc",
                table: "GuestOnboardingInvites",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OtpAttempts",
                table: "GuestOnboardingInvites",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "OtpCodeHash",
                table: "GuestOnboardingInvites",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OtpExpiresAtUtc",
                table: "GuestOnboardingInvites",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OtpVerifiedAtUtc",
                table: "GuestOnboardingInvites",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaidAtUtc",
                table: "GuestOnboardingInvites",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PaymentReceivedAmount",
                table: "GuestOnboardingInvites",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "RefundReason",
                table: "GuestOnboardingInvites",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RefundRequired",
                table: "GuestOnboardingInvites",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TokenHash",
                table: "GuestOnboardingInvites",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(@"
UPDATE ""GuestOnboardingInvites""
SET ""TokenHash"" = encode(sha256(convert_to(COALESCE(NULLIF(trim(""OnboardingToken""), ''), 'legacy-' || ""Id""::text), 'UTF8')), 'hex'),
    ""ExpiresAtUtc"" = ""CreatedAt"" + interval '48 hours',
    ""OnboardingStatus"" = CASE
        WHEN ""OnboardingStatus"" = 'PendingSelfRegistration' THEN 'LinkSent'
        WHEN ""OnboardingStatus"" = 'Completed' THEN 'Active'
        ELSE ""OnboardingStatus""
    END
WHERE ""TokenHash"" = '';

UPDATE ""GuestOnboardingInvites""
SET ""OnboardingToken"" = NULL
WHERE ""OnboardingStatus"" IN ('Active', 'Expired', 'Cancelled');

UPDATE ""GuestStays""
SET ""IdProofLast4"" = RIGHT(REGEXP_REPLACE(""IdProofNumber"", '[^A-Za-z0-9]', '', 'g'), 4),
    ""IdProofNumber"" = CASE
        WHEN LENGTH(REGEXP_REPLACE(COALESCE(""IdProofNumber"", ''), '[^A-Za-z0-9]', '', 'g')) > 0
            THEN 'XXXX-' || RIGHT(REGEXP_REPLACE(""IdProofNumber"", '[^A-Za-z0-9]', '', 'g'), 4)
        ELSE ""IdProofNumber""
    END
WHERE ""IdProofNumber"" IS NOT NULL AND ""IdProofNumber"" <> '';
");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true,
                filter: "\"Email\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Phone",
                table: "Users",
                column: "Phone");

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_BedId",
                table: "GuestOnboardingInvites",
                column: "BedId",
                unique: true,
                filter: "\"OnboardingStatus\" IN ('LinkSent', 'Opened', 'DetailsSubmitted', 'Paid')");

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_GatewayOrderId",
                table: "GuestOnboardingInvites",
                column: "GatewayOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_OnboardingToken",
                table: "GuestOnboardingInvites",
                column: "OnboardingToken");

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_TokenHash",
                table: "GuestOnboardingInvites",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_Email",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_Phone",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_GuestOnboardingInvites_BedId",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropIndex(
                name: "IX_GuestOnboardingInvites_GatewayOrderId",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropIndex(
                name: "IX_GuestOnboardingInvites_OnboardingToken",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropIndex(
                name: "IX_GuestOnboardingInvites_TokenHash",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "OtpAttempts",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "OtpCodeHash",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "OtpExpiresAtUtc",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "CashfreeAppId",
                table: "PgProperties");

            migrationBuilder.DropColumn(
                name: "CashfreeSecretKey",
                table: "PgProperties");

            migrationBuilder.DropColumn(
                name: "CashfreeWebhookSecret",
                table: "PgProperties");

            migrationBuilder.DropColumn(
                name: "HouseRules",
                table: "PgProperties");

            migrationBuilder.DropColumn(
                name: "IdProofFileKey",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "IdProofLast4",
                table: "GuestStays");

            migrationBuilder.DropColumn(
                name: "AcceptedHouseRules",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "AcceptedHouseRulesAtUtc",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "CancelledAtUtc",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "DetailsSubmittedAtUtc",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "ExpiredAtUtc",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "ExpiresAtUtc",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "GatewayOrderId",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "GuestEmail",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "OpenedAtUtc",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "OtpAttempts",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "OtpCodeHash",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "OtpExpiresAtUtc",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "OtpVerifiedAtUtc",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "PaidAtUtc",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "PaymentReceivedAmount",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "RefundReason",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "RefundRequired",
                table: "GuestOnboardingInvites");

            migrationBuilder.DropColumn(
                name: "TokenHash",
                table: "GuestOnboardingInvites");

            migrationBuilder.Sql(@"
UPDATE ""GuestOnboardingInvites""
SET ""OnboardingStatus"" = CASE
        WHEN ""OnboardingStatus"" IN ('LinkSent', 'Opened', 'DetailsSubmitted', 'Paid') THEN 'PendingSelfRegistration'
        WHEN ""OnboardingStatus"" = 'Active' THEN 'Completed'
        ELSE ""OnboardingStatus""
    END,
    ""OnboardingToken"" = COALESCE(""OnboardingToken"", 'rev-' || ""Id""::text);

UPDATE ""Users""
SET ""Email"" = 'guest-' || ""Id""::text || '@placeholder.local'
WHERE ""Email"" IS NULL;
");

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "Users",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "OnboardingToken",
                table: "GuestOnboardingInvites",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(128)",
                oldMaxLength: 128,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_BedId",
                table: "GuestOnboardingInvites",
                column: "BedId");

            migrationBuilder.CreateIndex(
                name: "IX_GuestOnboardingInvites_OnboardingToken",
                table: "GuestOnboardingInvites",
                column: "OnboardingToken",
                unique: true);
        }
    }
}
