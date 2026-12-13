using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PawsNClaws.Infastructure.Persistence.Cloud.Migrations
{
    /// <inheritdoc />
    public partial class AddWebsiteBookingPush : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BookingPushRevision",
                table: "WebsiteGroomingRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BookingPushEnabledAtUtc",
                table: "Customers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WebsiteBookingPushes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DecisionRevision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NextAttemptUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    FinishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Outcome = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebsiteBookingPushes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebsiteBookingPushes_WebsiteGroomingRequests_BookingId",
                        column: x => x.BookingId,
                        principalTable: "WebsiteGroomingRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteBookingPushes_BookingId_DecisionRevision",
                table: "WebsiteBookingPushes",
                columns: new[] { "BookingId", "DecisionRevision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteBookingPushes_FinishedAtUtc_NextAttemptUtc",
                table: "WebsiteBookingPushes",
                columns: new[] { "FinishedAtUtc", "NextAttemptUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebsiteBookingPushes");

            migrationBuilder.DropColumn(
                name: "BookingPushRevision",
                table: "WebsiteGroomingRequests");

            migrationBuilder.DropColumn(
                name: "BookingPushEnabledAtUtc",
                table: "Customers");
        }
    }
}
