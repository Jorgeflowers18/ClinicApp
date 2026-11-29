using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SedesActivas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "active",
                table: "institution_branches",
                type: "boolean",
                nullable: false,
                defaultValue: true); // las sedes que ya existen quedan activas (B1)

            migrationBuilder.AddCheckConstraint(
                name: "ck_institution_branches_main_active",
                table: "institution_branches",
                sql: "active OR NOT is_main");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_institution_branches_main_active",
                table: "institution_branches");

            migrationBuilder.DropColumn(
                name: "active",
                table: "institution_branches");
        }
    }
}
