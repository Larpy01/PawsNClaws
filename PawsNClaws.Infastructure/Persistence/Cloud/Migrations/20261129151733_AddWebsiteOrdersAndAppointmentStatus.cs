using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PawsNClaws.Infastructure.Persistence.Cloud.Migrations
{
    /// <inheritdoc />
    public partial class AddWebsiteOrdersAndAppointmentStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AvailableQuantity",
                table: "WebsiteProducts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "AppointmentCancelled",
                table: "WebsiteGroomingRequests",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "AppointmentStartsAtUtc",
                table: "WebsiteGroomingRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WebsiteOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false),
                    ItemsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DeliveredToShopAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    DecisionNote = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebsiteOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebsiteOrders_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteOrders_CustomerId_SubmittedAtUtc_Id",
                table: "WebsiteOrders",
                columns: new[] { "CustomerId", "SubmittedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteOrders_DeliveredToShopAtUtc_SubmittedAtUtc_Id",
                table: "WebsiteOrders",
                columns: new[] { "DeliveredToShopAtUtc", "SubmittedAtUtc", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebsiteOrders");

            migrationBuilder.DropColumn(
                name: "AvailableQuantity",
                table: "WebsiteProducts");

            migrationBuilder.DropColumn(
                name: "AppointmentCancelled",
                table: "WebsiteGroomingRequests");

            migrationBuilder.DropColumn(
                name: "AppointmentStartsAtUtc",
                table: "WebsiteGroomingRequests");
        }
    }
}
