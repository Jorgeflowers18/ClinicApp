using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CatalogosProfesionales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "specialty",
                table: "professionals",
                type: "character varying(250)",
                maxLength: 250,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(80)",
                oldMaxLength: 80);

            migrationBuilder.AddColumn<Guid>(
                name: "professional_type_id",
                table: "professionals",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "professional_types",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_professional_types", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "specialties",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_specialties", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "professional_specialties",
                columns: table => new
                {
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    specialty_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_professional_specialties", x => new { x.professional_id, x.specialty_id });
                    table.ForeignKey(
                        name: "fk_professional_specialties_professionals_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professionals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_professional_specialties_specialties_specialty_id",
                        column: x => x.specialty_id,
                        principalTable: "specialties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "specialty_professional_types",
                columns: table => new
                {
                    specialty_id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_type_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_specialty_professional_types", x => new { x.specialty_id, x.professional_type_id });
                    table.ForeignKey(
                        name: "fk_specialty_professional_types_professional_types_professiona",
                        column: x => x.professional_type_id,
                        principalTable: "professional_types",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_specialty_professional_types_specialties_specialty_id",
                        column: x => x.specialty_id,
                        principalTable: "specialties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_professionals_professional_type_id",
                table: "professionals",
                column: "professional_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_professional_specialties_specialty_id",
                table: "professional_specialties",
                column: "specialty_id");

            migrationBuilder.CreateIndex(
                name: "ix_professional_types_normalized_name",
                table: "professional_types",
                column: "normalized_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_specialties_normalized_name",
                table: "specialties",
                column: "normalized_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_specialty_professional_types_professional_type_id",
                table: "specialty_professional_types",
                column: "professional_type_id");

            migrationBuilder.AddForeignKey(
                name: "fk_professionals_professional_types_professional_type_id",
                table: "professionals",
                column: "professional_type_id",
                principalTable: "professional_types",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // E2: los textos existentes ("Ortodoncia · Endodoncia") se separan por "·". Cada nombre distinto (sin
            // mayúsculas ni tildes, como CatalogNames.Normalize) es una especialidad sin clasificar, vinculada a sus
            // profesionales. La extensión unaccent ya existe (migración CrearPacientes).
            const string names = """
                WITH parts AS (
                    SELECT p.id AS professional_id, regexp_replace(btrim(part), '\s+', ' ', 'g') AS name
                    FROM professionals p, regexp_split_to_table(p.specialty, '·') AS part
                ), cleaned AS (
                    SELECT professional_id, left(name, 80) AS name, left(lower(unaccent(name)), 80) AS normalized
                    FROM parts WHERE name <> ''
                )
                """;
            migrationBuilder.Sql(names + """
                INSERT INTO specialties (id, name, normalized_name, description, active, created_at, updated_at)
                SELECT gen_random_uuid(), min(name), normalized, '', true, now(), now() FROM cleaned GROUP BY normalized;
                """);
            migrationBuilder.Sql(names + """
                INSERT INTO professional_specialties (professional_id, specialty_id)
                SELECT DISTINCT cleaned.professional_id, s.id FROM cleaned JOIN specialties s ON s.normalized_name = cleaned.normalized;
                """);

            // E1: el texto pasa a ser el calculado (nombres del catálogo, en orden alfabético).
            migrationBuilder.Sql("""
                UPDATE professionals p SET specialty = linked.text
                FROM (
                    SELECT ps.professional_id, string_agg(s.name, ' · ' ORDER BY s.name) AS text
                    FROM professional_specialties ps JOIN specialties s ON s.id = ps.specialty_id
                    GROUP BY ps.professional_id
                ) linked
                WHERE linked.professional_id = p.id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_professionals_professional_types_professional_type_id",
                table: "professionals");

            migrationBuilder.DropTable(
                name: "professional_specialties");

            migrationBuilder.DropTable(
                name: "specialty_professional_types");

            migrationBuilder.DropTable(
                name: "professional_types");

            migrationBuilder.DropTable(
                name: "specialties");

            migrationBuilder.DropIndex(
                name: "ix_professionals_professional_type_id",
                table: "professionals");

            migrationBuilder.DropColumn(
                name: "professional_type_id",
                table: "professionals");

            // Vuelve a caber en 80 caracteres.
            migrationBuilder.Sql("UPDATE professionals SET specialty = left(specialty, 80);");

            migrationBuilder.AlterColumn<string>(
                name: "specialty",
                table: "professionals",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(250)",
                oldMaxLength: 250);
        }
    }
}
