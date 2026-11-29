using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PawsNClaws.Infastructure.Persistence.Local.Migrations
{
    /// <inheritdoc />
    public partial class AddWebsiteOrderFulfillment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AppointmentCancelled",
                table: "WebsiteBookingInbox",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "AppointmentId",
                table: "WebsiteBookingInbox",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AppointmentStartsAtUtc",
                table: "WebsiteBookingInbox",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DecisionRevision",
                table: "WebsiteBookingInbox",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PublishedRevision",
                table: "WebsiteBookingInbox",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WebsiteOrderInbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerName = table.Column<string>(type: "nvarchar(201)", maxLength: 201, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false),
                    ItemsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    DecisionNote = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    DecisionRevision = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PublishedRevision = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebsiteOrderInbox", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteBookingInbox_AppointmentId",
                table: "WebsiteBookingInbox",
                column: "AppointmentId",
                unique: true,
                filter: "[AppointmentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteOrderInbox_SubmittedAtUtc_Id",
                table: "WebsiteOrderInbox",
                columns: new[] { "SubmittedAtUtc", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebsiteOrderInbox");

            migrationBuilder.DropIndex(
                name: "IX_WebsiteBookingInbox_AppointmentId",
                table: "WebsiteBookingInbox");

            migrationBuilder.DropColumn(
                name: "AppointmentCancelled",
                table: "WebsiteBookingInbox");

            migrationBuilder.DropColumn(
                name: "AppointmentId",
                table: "WebsiteBookingInbox");

            migrationBuilder.DropColumn(
                name: "AppointmentStartsAtUtc",
                table: "WebsiteBookingInbox");

            migrationBuilder.DropColumn(
                name: "DecisionRevision",
                table: "WebsiteBookingInbox");

            migrationBuilder.DropColumn(
                name: "PublishedRevision",
                table: "WebsiteBookingInbox");
        }
    }
}
