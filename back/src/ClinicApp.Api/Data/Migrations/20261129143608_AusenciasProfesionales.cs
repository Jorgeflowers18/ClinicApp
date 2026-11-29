using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicApp.Api.Data.Migrations
{
    /// <summary>
    /// ADM-06: estado del profesional (ACTIVE, INACTIVE o RETIRED), con <c>active</c> como columna generada, y sus
    /// periodos de vacaciones y permisos.
    /// </summary>
    public partial class AusenciasProfesionales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "professionals",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "ACTIVE");

            // El estado sale de active. PostgreSQL no convierte una columna existente en generada: se borra y se vuelve a crear.
            migrationBuilder.Sql("UPDATE professionals SET status = CASE WHEN active THEN 'ACTIVE' ELSE 'INACTIVE' END;");
            migrationBuilder.DropColumn(
                name: "active",
                table: "professionals");
            migrationBuilder.AddColumn<bool>(
                name: "active",
                table: "professionals",
                type: "boolean",
                nullable: false,
                computedColumnSql: "status = 'ACTIVE'",
                stored: true);

            migrationBuilder.CreateTable(
                name: "professional_absences",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_professional_absences", x => x.id);
                    table.CheckConstraint("ck_professional_absences_dates", "end_date >= start_date");
                    table.CheckConstraint("ck_professional_absences_type", "type IN ('VACATION', 'LEAVE')");
                    table.ForeignKey(
                        name: "fk_professional_absences_professionals_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professionals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_professional_absences_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_professionals_status",
                table: "professionals",
                sql: "status IN ('ACTIVE', 'INACTIVE', 'RETIRED')");

            migrationBuilder.CreateIndex(
                name: "ix_professional_absences_created_by_user_id",
                table: "professional_absences",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_professional_absences_professional_id_start_date",
                table: "professional_absences",
                columns: new[] { "professional_id", "start_date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "professional_absences");

            migrationBuilder.DropCheckConstraint(
                name: "ck_professionals_status",
                table: "professionals");

            migrationBuilder.DropColumn(
                name: "active",
                table: "professionals");
            migrationBuilder.AddColumn<bool>(
                name: "active",
                table: "professionals",
                type: "boolean",
                nullable: false,
                defaultValue: true);
            // Retirado vuelve como inactivo.
            migrationBuilder.Sql("UPDATE professionals SET active = (status = 'ACTIVE');");

            migrationBuilder.DropColumn(
                name: "status",
                table: "professionals");
        }
    }
}
