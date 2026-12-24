using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PgManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class ExpandCommunicationLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "PropertyId",
                table: "CommunicationLogs",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<int>(
                name: "GuestId",
                table: "CommunicationLogs",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<string>(
                name: "ErrorMessage",
                table: "CommunicationLogs",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExternalMessageId",
                table: "CommunicationLogs",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GuestName",
                table: "CommunicationLogs",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecipientPhone",
                table: "CommunicationLogs",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TemplateName",
                table: "CommunicationLogs",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommunicationLogs_ExternalMessageId",
                table: "CommunicationLogs",
                column: "ExternalMessageId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CommunicationLogs_ExternalMessageId",
                table: "CommunicationLogs");

            migrationBuilder.DropColumn(
                name: "ErrorMessage",
                table: "CommunicationLogs");

            migrationBuilder.DropColumn(
                name: "ExternalMessageId",
                table: "CommunicationLogs");

            migrationBuilder.DropColumn(
                name: "GuestName",
                table: "CommunicationLogs");

            migrationBuilder.DropColumn(
                name: "RecipientPhone",
                table: "CommunicationLogs");

            migrationBuilder.DropColumn(
                name: "TemplateName",
                table: "CommunicationLogs");

            migrationBuilder.AlterColumn<int>(
                name: "PropertyId",
                table: "CommunicationLogs",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "GuestId",
                table: "CommunicationLogs",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
