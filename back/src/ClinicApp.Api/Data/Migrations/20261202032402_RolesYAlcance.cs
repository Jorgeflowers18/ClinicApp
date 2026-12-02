using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RolesYAlcance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_treatment_assignments_professional_id",
                table: "treatment_assignments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_staff_members_role",
                table: "staff_members");

            migrationBuilder.DropCheckConstraint(
                name: "ck_access_roles_builtin",
                table: "access_roles");

            migrationBuilder.AddColumn<string>(
                name: "scope",
                table: "staff_members",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "clinica");

            migrationBuilder.CreateIndex(
                name: "ix_treatment_assignments_professional_id_start_date",
                table: "treatment_assignments",
                columns: new[] { "professional_id", "start_date" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_staff_members_admin_scope",
                table: "staff_members",
                sql: "scope = 'clinica' OR role <> 'admin'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_staff_members_role",
                table: "staff_members",
                sql: "role IN ('admin', 'recepcion', 'medico', 'inventario')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_staff_members_scope",
                table: "staff_members",
                sql: "scope IN ('clinica', 'sedes')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_access_roles_builtin",
                table: "access_roles",
                sql: "builtin IS NULL OR builtin IN ('admin', 'recepcion', 'medico', 'inventario')");

            // MC-03: los roles de sistema de cada clínica.
            migrationBuilder.Sql("""
                -- Personal médico: su agenda (sin agendar) en lugar de "Citas"; la historia, solo de sus pacientes.
                UPDATE access_roles SET modules = array_replace(modules, 'citas', 'mi_agenda'), updated_at = now()
                WHERE builtin = 'medico' AND 'citas' = ANY(modules);
                -- Administrador: todo, también los dos módulos nuevos.
                UPDATE access_roles SET modules = modules || ARRAY['mi_agenda', 'historias_todas'], updated_at = now()
                WHERE builtin = 'admin' AND NOT 'historias_todas' = ANY(modules);
                -- Los roles propios con historia clínica siguen viendo todas las historias: nadie pierde lo que veía.
                UPDATE access_roles SET modules = modules || ARRAY['historias_todas'], updated_at = now()
                WHERE builtin IS NULL AND 'historia_clinica' = ANY(modules) AND NOT 'historias_todas' = ANY(modules);
                -- Jefe de inventario en cada clínica, sin asignárselo a nadie.
                INSERT INTO access_roles (id, institution_id, name, normalized_name, description, active, builtin, modules, created_at, updated_at)
                SELECT gen_random_uuid(), i.id, 'Jefe de inventario', 'jefe de inventario', 'Rol de sistema: el inventario (MC-03)', true,
                       'inventario', ARRAY['panel', 'inventario'], now(), now()
                FROM institutions i
                WHERE NOT EXISTS (SELECT 1 FROM access_roles r WHERE r.institution_id = i.id AND r.builtin = 'inventario')
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM staff_members WHERE role = 'inventario')
                       OR EXISTS (SELECT 1 FROM staff_member_access_roles l JOIN access_roles r ON r.id = l.access_role_id WHERE r.builtin = 'inventario') THEN
                        RAISE EXCEPTION 'Hay personal con el rol Jefe de inventario: RolesYAlcance no se puede revertir.';
                    END IF;
                END $$;
                DELETE FROM access_roles WHERE builtin = 'inventario';
                UPDATE access_roles SET modules = array_replace(modules, 'mi_agenda', 'citas') WHERE builtin = 'medico';
                UPDATE access_roles SET modules = array_remove(array_remove(modules, 'mi_agenda'), 'historias_todas');
                """);

            migrationBuilder.DropIndex(
                name: "ix_treatment_assignments_professional_id_start_date",
                table: "treatment_assignments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_staff_members_admin_scope",
                table: "staff_members");

            migrationBuilder.DropCheckConstraint(
                name: "ck_staff_members_role",
                table: "staff_members");

            migrationBuilder.DropCheckConstraint(
                name: "ck_staff_members_scope",
                table: "staff_members");

            migrationBuilder.DropCheckConstraint(
                name: "ck_access_roles_builtin",
                table: "access_roles");

            migrationBuilder.DropColumn(
                name: "scope",
                table: "staff_members");

            migrationBuilder.CreateIndex(
                name: "ix_treatment_assignments_professional_id",
                table: "treatment_assignments",
                column: "professional_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_staff_members_role",
                table: "staff_members",
                sql: "role IN ('admin', 'recepcion', 'medico')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_access_roles_builtin",
                table: "access_roles",
                sql: "builtin IS NULL OR builtin IN ('admin', 'recepcion', 'medico')");
        }
    }
}
