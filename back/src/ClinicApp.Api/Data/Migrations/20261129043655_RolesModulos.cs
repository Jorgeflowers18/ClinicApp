using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RolesModulos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "access_roles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    builtin = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    modules = table.Column<List<string>>(type: "text[]", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_access_roles", x => x.id);
                    table.CheckConstraint("ck_access_roles_builtin", "builtin IS NULL OR builtin IN ('admin', 'recepcion', 'medico')");
                });

            migrationBuilder.CreateTable(
                name: "user_access_roles",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    access_role_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_access_roles", x => new { x.user_id, x.access_role_id });
                    table.ForeignKey(
                        name: "fk_user_access_roles_access_roles_access_role_id",
                        column: x => x.access_role_id,
                        principalTable: "access_roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_user_access_roles_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_access_roles_builtin",
                table: "access_roles",
                column: "builtin",
                unique: true,
                filter: "builtin IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_access_roles_normalized_name",
                table: "access_roles",
                column: "normalized_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_access_roles_access_role_id",
                table: "user_access_roles",
                column: "access_role_id");

            // Los tres roles de sistema, con exactamente lo que permitían los roles fijos (AccessModules.BuiltinGrants)
            // y los nombres que ya mostraba el frontend (roleLabels). Ids fijos: AccessRole.AdminId, RecepcionId y MedicoId.
            migrationBuilder.Sql("""
                INSERT INTO access_roles (id, name, normalized_name, description, active, builtin, modules, created_at, updated_at) VALUES
                ('01940000-0000-7000-8000-000000000001', 'Administrador', 'administrador', 'Rol de sistema: acceso completo', true, 'admin',
                 ARRAY['panel','pacientes','citas','historia_clinica','tratamientos','inventario','mensajeria','finanzas','reportes','accesos','administracion','perfil_institucional'], now(), now()),
                ('01940000-0000-7000-8000-000000000002', 'Recepción', 'recepcion', 'Rol de sistema', true, 'recepcion',
                 ARRAY['panel','pacientes','citas','tratamientos','inventario','mensajeria','finanzas'], now(), now()),
                ('01940000-0000-7000-8000-000000000003', 'Personal médico', 'personal medico', 'Rol de sistema', true, 'medico',
                 ARRAY['panel','pacientes','citas','historia_clinica','tratamientos'], now(), now());
                """);

            // Cada cuenta recibe el rol de sistema de su rol base: nada cambia hasta que el admin edite un rol.
            migrationBuilder.Sql("""
                INSERT INTO user_access_roles (user_id, access_role_id)
                SELECT id, CASE role
                    WHEN 'admin' THEN '01940000-0000-7000-8000-000000000001'::uuid
                    WHEN 'medico' THEN '01940000-0000-7000-8000-000000000003'::uuid
                    ELSE '01940000-0000-7000-8000-000000000002'::uuid END
                FROM users;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_access_roles");

            migrationBuilder.DropTable(
                name: "access_roles");
        }
    }
}
