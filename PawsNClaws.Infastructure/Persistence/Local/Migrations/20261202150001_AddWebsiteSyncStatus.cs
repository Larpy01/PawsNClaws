using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PawsNClaws.Infastructure.Persistence.Local.Migrations;

public partial class AddWebsiteSyncStatus : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WebsiteSyncStatus",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false),
                CheckedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                Succeeded = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_WebsiteSyncStatus", row => row.Id));
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "WebsiteSyncStatus");
}
