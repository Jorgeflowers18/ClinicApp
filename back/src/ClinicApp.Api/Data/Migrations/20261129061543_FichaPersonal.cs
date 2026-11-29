using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class FichaPersonal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "staff_members",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: true),
                    first_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    last_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    document_type = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    document_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    phone = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_members", x => x.id);
                    table.CheckConstraint("ck_staff_members_account_or_professional", "user_id IS NOT NULL OR professional_id IS NOT NULL");
                    table.CheckConstraint("ck_staff_members_document_type", "document_type IN ('cedula', 'pasaporte', 'extranjero', 'ruc', 'otro')");
                    table.ForeignKey(
                        name: "fk_staff_members_professionals_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professionals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_staff_members_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "staff_branch_assignments",
                columns: table => new
                {
                    staff_member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_branch_assignments", x => new { x.staff_member_id, x.branch_id });
                    table.ForeignKey(
                        name: "fk_staff_branch_assignments_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_staff_branch_assignments_staff_members_staff_member_id",
                        column: x => x.staff_member_id,
                        principalTable: "staff_members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_staff_branch_assignments_branch_id",
                table: "staff_branch_assignments",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_document",
                table: "staff_members",
                columns: new[] { "document_type", "document_number" },
                unique: true,
                filter: "document_number <> ''");

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_professional_id",
                table: "staff_members",
                column: "professional_id",
                unique: true,
                filter: "professional_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_user_id",
                table: "staff_members",
                column: "user_id",
                unique: true,
                filter: "user_id IS NOT NULL");

            // Una persona por cada cuenta (con su profesional, si está vinculado) y una por cada profesional sin cuenta.
            // Nombres: primera palabra como nombres y el resto como apellidos (como StaffPeople.SplitName y el front).
            // Con profesional se usa su nombre, como hace StaffPeople al vincularlos.
            const string split = """
                left(split_part(btrim({0}), ' ', 1), 80),
                left(btrim(substr(btrim({0}), length(split_part(btrim({0}), ' ', 1)) + 1)), 80)
                """;
            migrationBuilder.Sql($"""
                INSERT INTO staff_members (id, user_id, professional_id, first_name, last_name, document_type, document_number, phone, created_at, updated_at)
                SELECT gen_random_uuid(), u.id, u.professional_id, {string.Format(split, "coalesce(p.name, u.name)")}, 'otro', '', '', now(), now()
                FROM users u LEFT JOIN professionals p ON p.id = u.professional_id;
                """);
            migrationBuilder.Sql($"""
                INSERT INTO staff_members (id, user_id, professional_id, first_name, last_name, document_type, document_number, phone, created_at, updated_at)
                SELECT gen_random_uuid(), NULL, p.id, {string.Format(split, "p.name")}, 'otro', '', '', now(), now()
                FROM professionals p
                WHERE NOT EXISTS (SELECT 1 FROM users u WHERE u.professional_id = p.id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "staff_branch_assignments");

            migrationBuilder.DropTable(
                name: "staff_members");
        }
    }
}
