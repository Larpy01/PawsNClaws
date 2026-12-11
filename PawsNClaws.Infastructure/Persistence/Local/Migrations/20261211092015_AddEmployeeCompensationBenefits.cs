using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PawsNClaws.Infastructure.Persistence.Local.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeCompensationBenefits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing payroll included all three contributions whenever a saved rate was used.
            migrationBuilder.AddColumn<bool>(
                name: "PagIbigApplies",
                table: "EmployeePayRate",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "PayGrade",
                table: "EmployeePayRate",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PhilHealthApplies",
                table: "EmployeePayRate",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "SssApplies",
                table: "EmployeePayRate",
                type: "bit",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PagIbigApplies",
                table: "EmployeePayRate");

            migrationBuilder.DropColumn(
                name: "PayGrade",
                table: "EmployeePayRate");

            migrationBuilder.DropColumn(
                name: "PhilHealthApplies",
                table: "EmployeePayRate");

            migrationBuilder.DropColumn(
                name: "SssApplies",
                table: "EmployeePayRate");
        }
    }
}
