using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PawsNClaws.Infastructure.Persistence.Cloud.Migrations;

public partial class AddWebsitePrivacyRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "DataDeletionRequestedAtUtc",
            table: "Customers",
            type: "datetime2",
            nullable: true);
        migrationBuilder.AddColumn<DateTime>(
            name: "TermsAcceptedAtUtc",
            table: "Customers",
            type: "datetime2",
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "TermsVersion",
            table: "Customers",
            type: "nvarchar(20)",
            maxLength: 20,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "DataDeletionRequestedAtUtc", table: "Customers");
        migrationBuilder.DropColumn(name: "TermsAcceptedAtUtc", table: "Customers");
        migrationBuilder.DropColumn(name: "TermsVersion", table: "Customers");
    }
}
