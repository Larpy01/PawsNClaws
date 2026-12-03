using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PawsNClaws.Infastructure.Persistence.Cloud.Migrations;

public partial class AddShopProfileSharing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ShopPhone", table: "Customers", type: "nvarchar(11)", maxLength: 11, nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "ShopProfileRevision", table: "Customers", type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "PublishedShopProfileRevision", table: "Customers", type: "uniqueidentifier", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "ShopPhone", table: "Customers");
        migrationBuilder.DropColumn(name: "ShopProfileRevision", table: "Customers");
        migrationBuilder.DropColumn(name: "PublishedShopProfileRevision", table: "Customers");
    }
}
