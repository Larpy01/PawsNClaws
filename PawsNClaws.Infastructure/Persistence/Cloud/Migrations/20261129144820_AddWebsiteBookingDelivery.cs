using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PawsNClaws.Infastructure.Persistence.Cloud.Migrations
{
    /// <inheritdoc />
    public partial class AddWebsiteBookingDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DeliveredToShopAtUtc",
                table: "WebsiteGroomingRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteGroomingRequests_DeliveredToShopAtUtc_SubmittedAtUtc_Id",
                table: "WebsiteGroomingRequests",
                columns: new[] { "DeliveredToShopAtUtc", "SubmittedAtUtc", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WebsiteGroomingRequests_DeliveredToShopAtUtc_SubmittedAtUtc_Id",
                table: "WebsiteGroomingRequests");

            migrationBuilder.DropColumn(
                name: "DeliveredToShopAtUtc",
                table: "WebsiteGroomingRequests");
        }
    }
}
