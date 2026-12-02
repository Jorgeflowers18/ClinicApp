using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class MultiClinica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // MC-01: la primera clínica (la de siempre) existe antes de referenciarla. En una base nueva la crea esta
            // migración; InstitutionSeeder la puede renombrar si está vacía.
            migrationBuilder.Sql("""
                INSERT INTO institutions (id, name, subtitle, legal_name, ruc, phone, email, address, website, logo_text, notes, hours, updated_at)
                VALUES ('00000000-0000-7000-8000-0000000000c1', 'ClinicApp Odontología', '', '', '', '', '', '', '', 'CA', '',
                        'Lunes a viernes: 08:00 - 18:00' || chr(10) || 'Sábados: 08:00 - 13:00', now())
                ON CONFLICT (id) DO NOTHING;
                """);

            // Lo que pasa de la cuenta a su ficha (rol, profesional, estado y roles de acceso), antes de borrarlo.
            migrationBuilder.Sql("""
                CREATE TABLE mc01_users AS SELECT id, role, professional_id, status FROM users;
                CREATE TABLE mc01_user_access_roles AS SELECT user_id, access_role_id FROM user_access_roles;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_users_professionals_professional_id",
                table: "users");

            migrationBuilder.DropTable(
                name: "user_access_roles");

            migrationBuilder.DropIndex(
                name: "ix_users_professional_id",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_role",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ix_staff_members_document",
                table: "staff_members");

            migrationBuilder.DropIndex(
                name: "ix_staff_members_user_id",
                table: "staff_members");

            migrationBuilder.DropIndex(
                name: "ix_specialties_normalized_name",
                table: "specialties");

            migrationBuilder.DropIndex(
                name: "ix_rooms_name_active",
                table: "rooms");

            migrationBuilder.DropIndex(
                name: "ix_professional_types_normalized_name",
                table: "professional_types");

            migrationBuilder.DropIndex(
                name: "ix_patients_record_number",
                table: "patients");

            migrationBuilder.DropIndex(
                name: "ix_message_templates_type_channel",
                table: "message_templates");

            migrationBuilder.DropIndex(
                name: "ix_access_roles_builtin",
                table: "access_roles");

            migrationBuilder.DropIndex(
                name: "ix_access_roles_normalized_name",
                table: "access_roles");

            migrationBuilder.DropIndex(
                name: "ix_access_requests_open_email",
                table: "access_requests");

            migrationBuilder.DropColumn(
                name: "professional_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "role",
                table: "users");

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "treatments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "treatment_assignments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "suppliers",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "stock_movements",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "stock_lots",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "sterilization_cycles",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "staff_members",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<DateTime>(
                name: "last_selected_at",
                table: "staff_members",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "role",
                table: "staff_members",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "staff_members",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "active");

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "specialties",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "schedule_blocks",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "rooms",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "refresh_tokens",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "purchase_orders",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "professionals",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "professional_types",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "professional_absences",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AlterColumn<int>(
                name: "record_number",
                table: "patients",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValueSql: "nextval('patient_record_number_seq')");

            migrationBuilder.DropSequence(
                name: "patient_record_number_seq");

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "patients",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "outbound_messages",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "message_templates",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "inventory_items",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<bool>(
                name: "active",
                table: "institutions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "created_at",
                table: "institutions",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<int>(
                name: "next_record_number",
                table: "institutions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "slug",
                table: "institutions",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "time_zone",
                table: "institutions",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "financial_payments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "clinical_records",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "clinical_encounters",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "clinical_attachments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "archive_tags",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "archive_categories",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "appointments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "access_roles",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.AddColumn<Guid>(
                name: "institution_id",
                table: "access_requests",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.CreateTable(
                name: "staff_member_access_roles",
                columns: table => new
                {
                    staff_member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    access_role_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_member_access_roles", x => new { x.staff_member_id, x.access_role_id });
                    table.ForeignKey(
                        name: "fk_staff_member_access_roles_access_roles_access_role_id",
                        column: x => x.access_role_id,
                        principalTable: "access_roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_staff_member_access_roles_staff_members_staff_member_id",
                        column: x => x.staff_member_id,
                        principalTable: "staff_members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // La primera clínica: su código, su zona horaria, activa y el contador de historias (MC-01 § 5).
            migrationBuilder.Sql("""
                UPDATE institutions SET
                    slug = CASE WHEN id = '00000000-0000-7000-8000-0000000000c1' THEN 'demo' ELSE 'clinica-' || left(replace(id::text, '-', ''), 12) END,
                    time_zone = 'America/Guayaquil',
                    active = true,
                    created_at = now(),
                    next_record_number = COALESCE((SELECT max(record_number) FROM patients), 0) + 1;
                """);

            // Cada cuenta, con su ficha: el rol, el profesional y el estado pasan de users a staff_members.
            migrationBuilder.Sql("""
                INSERT INTO staff_members (id, institution_id, user_id, first_name, last_name, document_type, document_number, phone, created_at, updated_at, role, status)
                SELECT gen_random_uuid(), '00000000-0000-7000-8000-0000000000c1', u.id, split_part(u.name, ' ', 1), btrim(substr(u.name, length(split_part(u.name, ' ', 1)) + 1)),
                       'otro', '', '', now(), now(), '', 'active'
                FROM users u WHERE NOT EXISTS (SELECT 1 FROM staff_members m WHERE m.user_id = u.id);

                UPDATE staff_members m SET
                    role = u.role,
                    status = CASE WHEN u.status = 'inactive' THEN 'inactive' ELSE 'active' END,
                    professional_id = COALESCE(m.professional_id, u.professional_id)
                FROM mc01_users u WHERE m.user_id = u.id;
                UPDATE staff_members SET role = 'medico' WHERE role = '';

                -- La baja era de la persona; ahora es de su ficha. El bloqueo sigue siendo de la persona.
                UPDATE users SET status = 'active' WHERE status = 'inactive';

                INSERT INTO staff_member_access_roles (staff_member_id, access_role_id)
                SELECT m.id, a.access_role_id FROM mc01_user_access_roles a JOIN staff_members m ON m.user_id = a.user_id;
                """);

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e1"),
                column: "institution_id",
                value: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e2"),
                column: "institution_id",
                value: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e3"),
                column: "institution_id",
                value: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e4"),
                column: "institution_id",
                value: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e5"),
                column: "institution_id",
                value: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e6"),
                column: "institution_id",
                value: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000f1"),
                column: "institution_id",
                value: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000f2"),
                column: "institution_id",
                value: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000f3"),
                column: "institution_id",
                value: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000f4"),
                column: "institution_id",
                value: new Guid("00000000-0000-7000-8000-0000000000c1"));

            migrationBuilder.CreateIndex(
                name: "ix_treatments_institution_id",
                table: "treatments",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_treatment_assignments_institution_id",
                table: "treatment_assignments",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_institution_id",
                table: "suppliers",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_institution_id",
                table: "stock_movements",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_lots_institution_id",
                table: "stock_lots",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_sterilization_cycles_institution_id",
                table: "sterilization_cycles",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_document",
                table: "staff_members",
                columns: new[] { "institution_id", "document_type", "document_number" },
                unique: true,
                filter: "document_number <> ''");

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_institution_id_user_id",
                table: "staff_members",
                columns: new[] { "institution_id", "user_id" },
                unique: true,
                filter: "user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_user_id",
                table: "staff_members",
                column: "user_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_staff_members_role",
                table: "staff_members",
                sql: "role IN ('admin', 'recepcion', 'medico')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_staff_members_status",
                table: "staff_members",
                sql: "status IN ('active', 'inactive')");

            migrationBuilder.CreateIndex(
                name: "ix_specialties_institution_id_normalized_name",
                table: "specialties",
                columns: new[] { "institution_id", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_schedule_blocks_institution_id",
                table: "schedule_blocks",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_rooms_name_active",
                table: "rooms",
                columns: new[] { "institution_id", "name" },
                unique: true,
                filter: "active");

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_institution_id",
                table: "refresh_tokens",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_institution_id",
                table: "purchase_orders",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_professionals_institution_id",
                table: "professionals",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_professional_types_institution_id_normalized_name",
                table: "professional_types",
                columns: new[] { "institution_id", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_professional_absences_institution_id",
                table: "professional_absences",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_patients_institution_id_record_number",
                table: "patients",
                columns: new[] { "institution_id", "record_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_institution_id",
                table: "outbound_messages",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_message_templates_institution_id_type_channel",
                table: "message_templates",
                columns: new[] { "institution_id", "type", "channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inventory_items_institution_id",
                table: "inventory_items",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_institutions_slug",
                table: "institutions",
                column: "slug",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_institutions_next_record_number",
                table: "institutions",
                sql: "next_record_number >= 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_institutions_slug",
                table: "institutions",
                sql: "slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'");

            migrationBuilder.CreateIndex(
                name: "ix_financial_payments_institution_id",
                table: "financial_payments",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_records_institution_id",
                table: "clinical_records",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_encounters_institution_id",
                table: "clinical_encounters",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachments_institution_id",
                table: "clinical_attachments",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_archive_tags_institution_id",
                table: "archive_tags",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_archive_categories_institution_id",
                table: "archive_categories",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_appointments_institution_id",
                table: "appointments",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_access_roles_institution_id_builtin",
                table: "access_roles",
                columns: new[] { "institution_id", "builtin" },
                unique: true,
                filter: "builtin IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_access_roles_institution_id_normalized_name",
                table: "access_roles",
                columns: new[] { "institution_id", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_access_requests_open_email",
                table: "access_requests",
                columns: new[] { "institution_id", "email" },
                unique: true,
                filter: "status <> 'created'");

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_access_roles_access_role_id",
                table: "staff_member_access_roles",
                column: "access_role_id");

            migrationBuilder.AddForeignKey(
                name: "fk_access_requests_institutions_institution_id",
                table: "access_requests",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_access_roles_institutions_institution_id",
                table: "access_roles",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_appointments_institutions_institution_id",
                table: "appointments",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_archive_categories_institutions_institution_id",
                table: "archive_categories",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_archive_tags_institutions_institution_id",
                table: "archive_tags",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_clinical_attachments_institutions_institution_id",
                table: "clinical_attachments",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_clinical_encounters_institutions_institution_id",
                table: "clinical_encounters",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_clinical_records_institutions_institution_id",
                table: "clinical_records",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_financial_payments_institutions_institution_id",
                table: "financial_payments",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_inventory_items_institutions_institution_id",
                table: "inventory_items",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_message_templates_institutions_institution_id",
                table: "message_templates",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_outbound_messages_institutions_institution_id",
                table: "outbound_messages",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_patients_institutions_institution_id",
                table: "patients",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_professional_absences_institutions_institution_id",
                table: "professional_absences",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_professional_types_institutions_institution_id",
                table: "professional_types",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_professionals_institutions_institution_id",
                table: "professionals",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_purchase_orders_institutions_institution_id",
                table: "purchase_orders",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_refresh_tokens_institutions_institution_id",
                table: "refresh_tokens",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_rooms_institutions_institution_id",
                table: "rooms",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_schedule_blocks_institutions_institution_id",
                table: "schedule_blocks",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_specialties_institutions_institution_id",
                table: "specialties",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_staff_members_institutions_institution_id",
                table: "staff_members",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sterilization_cycles_institutions_institution_id",
                table: "sterilization_cycles",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_stock_lots_institutions_institution_id",
                table: "stock_lots",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_stock_movements_institutions_institution_id",
                table: "stock_movements",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_suppliers_institutions_institution_id",
                table: "suppliers",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_treatment_assignments_institutions_institution_id",
                table: "treatment_assignments",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_treatments_institutions_institution_id",
                table: "treatments",
                column: "institution_id",
                principalTable: "institutions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // La API siempre manda la clínica: ninguna fila nueva debe caer en la primera clínica por descuido.
            migrationBuilder.Sql("""
                DO $$
                DECLARE t text;
                BEGIN
                    FOR t IN SELECT table_name FROM information_schema.columns
                             WHERE table_schema = 'public' AND column_name = 'institution_id' AND column_default IS NOT NULL
                    LOOP
                        EXECUTE format('ALTER TABLE %I ALTER COLUMN institution_id DROP DEFAULT', t);
                    END LOOP;
                END $$;
                ALTER TABLE staff_members ALTER COLUMN role DROP DEFAULT;
                DROP TABLE mc01_users;
                DROP TABLE mc01_user_access_roles;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF (SELECT count(*) FROM institutions) > 1 THEN
                        RAISE EXCEPTION 'Hay más de una clínica: MultiClinica no se puede revertir sin perder datos.';
                    END IF;
                END $$;
                CREATE TABLE mc01_members AS SELECT id, user_id, role, professional_id, status FROM staff_members WHERE user_id IS NOT NULL;
                CREATE TABLE mc01_member_roles AS SELECT staff_member_id, access_role_id FROM staff_member_access_roles;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_access_requests_institutions_institution_id",
                table: "access_requests");

            migrationBuilder.DropForeignKey(
                name: "fk_access_roles_institutions_institution_id",
                table: "access_roles");

            migrationBuilder.DropForeignKey(
                name: "fk_appointments_institutions_institution_id",
                table: "appointments");

            migrationBuilder.DropForeignKey(
                name: "fk_archive_categories_institutions_institution_id",
                table: "archive_categories");

            migrationBuilder.DropForeignKey(
                name: "fk_archive_tags_institutions_institution_id",
                table: "archive_tags");

            migrationBuilder.DropForeignKey(
                name: "fk_clinical_attachments_institutions_institution_id",
                table: "clinical_attachments");

            migrationBuilder.DropForeignKey(
                name: "fk_clinical_encounters_institutions_institution_id",
                table: "clinical_encounters");

            migrationBuilder.DropForeignKey(
                name: "fk_clinical_records_institutions_institution_id",
                table: "clinical_records");

            migrationBuilder.DropForeignKey(
                name: "fk_financial_payments_institutions_institution_id",
                table: "financial_payments");

            migrationBuilder.DropForeignKey(
                name: "fk_inventory_items_institutions_institution_id",
                table: "inventory_items");

            migrationBuilder.DropForeignKey(
                name: "fk_message_templates_institutions_institution_id",
                table: "message_templates");

            migrationBuilder.DropForeignKey(
                name: "fk_outbound_messages_institutions_institution_id",
                table: "outbound_messages");

            migrationBuilder.DropForeignKey(
                name: "fk_patients_institutions_institution_id",
                table: "patients");

            migrationBuilder.DropForeignKey(
                name: "fk_professional_absences_institutions_institution_id",
                table: "professional_absences");

            migrationBuilder.DropForeignKey(
                name: "fk_professional_types_institutions_institution_id",
                table: "professional_types");

            migrationBuilder.DropForeignKey(
                name: "fk_professionals_institutions_institution_id",
                table: "professionals");

            migrationBuilder.DropForeignKey(
                name: "fk_purchase_orders_institutions_institution_id",
                table: "purchase_orders");

            migrationBuilder.DropForeignKey(
                name: "fk_refresh_tokens_institutions_institution_id",
                table: "refresh_tokens");

            migrationBuilder.DropForeignKey(
                name: "fk_rooms_institutions_institution_id",
                table: "rooms");

            migrationBuilder.DropForeignKey(
                name: "fk_schedule_blocks_institutions_institution_id",
                table: "schedule_blocks");

            migrationBuilder.DropForeignKey(
                name: "fk_specialties_institutions_institution_id",
                table: "specialties");

            migrationBuilder.DropForeignKey(
                name: "fk_staff_members_institutions_institution_id",
                table: "staff_members");

            migrationBuilder.DropForeignKey(
                name: "fk_sterilization_cycles_institutions_institution_id",
                table: "sterilization_cycles");

            migrationBuilder.DropForeignKey(
                name: "fk_stock_lots_institutions_institution_id",
                table: "stock_lots");

            migrationBuilder.DropForeignKey(
                name: "fk_stock_movements_institutions_institution_id",
                table: "stock_movements");

            migrationBuilder.DropForeignKey(
                name: "fk_suppliers_institutions_institution_id",
                table: "suppliers");

            migrationBuilder.DropForeignKey(
                name: "fk_treatment_assignments_institutions_institution_id",
                table: "treatment_assignments");

            migrationBuilder.DropForeignKey(
                name: "fk_treatments_institutions_institution_id",
                table: "treatments");

            migrationBuilder.DropTable(
                name: "staff_member_access_roles");

            migrationBuilder.DropIndex(
                name: "ix_treatments_institution_id",
                table: "treatments");

            migrationBuilder.DropIndex(
                name: "ix_treatment_assignments_institution_id",
                table: "treatment_assignments");

            migrationBuilder.DropIndex(
                name: "ix_suppliers_institution_id",
                table: "suppliers");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_institution_id",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "ix_stock_lots_institution_id",
                table: "stock_lots");

            migrationBuilder.DropIndex(
                name: "ix_sterilization_cycles_institution_id",
                table: "sterilization_cycles");

            migrationBuilder.DropIndex(
                name: "ix_staff_members_document",
                table: "staff_members");

            migrationBuilder.DropIndex(
                name: "ix_staff_members_institution_id_user_id",
                table: "staff_members");

            migrationBuilder.DropIndex(
                name: "ix_staff_members_user_id",
                table: "staff_members");

            migrationBuilder.DropCheckConstraint(
                name: "ck_staff_members_role",
                table: "staff_members");

            migrationBuilder.DropCheckConstraint(
                name: "ck_staff_members_status",
                table: "staff_members");

            migrationBuilder.DropIndex(
                name: "ix_specialties_institution_id_normalized_name",
                table: "specialties");

            migrationBuilder.DropIndex(
                name: "ix_schedule_blocks_institution_id",
                table: "schedule_blocks");

            migrationBuilder.DropIndex(
                name: "ix_rooms_name_active",
                table: "rooms");

            migrationBuilder.DropIndex(
                name: "ix_refresh_tokens_institution_id",
                table: "refresh_tokens");

            migrationBuilder.DropIndex(
                name: "ix_purchase_orders_institution_id",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "ix_professionals_institution_id",
                table: "professionals");

            migrationBuilder.DropIndex(
                name: "ix_professional_types_institution_id_normalized_name",
                table: "professional_types");

            migrationBuilder.DropIndex(
                name: "ix_professional_absences_institution_id",
                table: "professional_absences");

            migrationBuilder.DropIndex(
                name: "ix_patients_institution_id_record_number",
                table: "patients");

            migrationBuilder.DropIndex(
                name: "ix_outbound_messages_institution_id",
                table: "outbound_messages");

            migrationBuilder.DropIndex(
                name: "ix_message_templates_institution_id_type_channel",
                table: "message_templates");

            migrationBuilder.DropIndex(
                name: "ix_inventory_items_institution_id",
                table: "inventory_items");

            migrationBuilder.DropIndex(
                name: "ix_institutions_slug",
                table: "institutions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_institutions_next_record_number",
                table: "institutions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_institutions_slug",
                table: "institutions");

            migrationBuilder.DropIndex(
                name: "ix_financial_payments_institution_id",
                table: "financial_payments");

            migrationBuilder.DropIndex(
                name: "ix_clinical_records_institution_id",
                table: "clinical_records");

            migrationBuilder.DropIndex(
                name: "ix_clinical_encounters_institution_id",
                table: "clinical_encounters");

            migrationBuilder.DropIndex(
                name: "ix_clinical_attachments_institution_id",
                table: "clinical_attachments");

            migrationBuilder.DropIndex(
                name: "ix_archive_tags_institution_id",
                table: "archive_tags");

            migrationBuilder.DropIndex(
                name: "ix_archive_categories_institution_id",
                table: "archive_categories");

            migrationBuilder.DropIndex(
                name: "ix_appointments_institution_id",
                table: "appointments");

            migrationBuilder.DropIndex(
                name: "ix_access_roles_institution_id_builtin",
                table: "access_roles");

            migrationBuilder.DropIndex(
                name: "ix_access_roles_institution_id_normalized_name",
                table: "access_roles");

            migrationBuilder.DropIndex(
                name: "ix_access_requests_open_email",
                table: "access_requests");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "treatments");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "treatment_assignments");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "suppliers");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "stock_lots");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "sterilization_cycles");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "staff_members");

            migrationBuilder.DropColumn(
                name: "last_selected_at",
                table: "staff_members");

            migrationBuilder.DropColumn(
                name: "role",
                table: "staff_members");

            migrationBuilder.DropColumn(
                name: "status",
                table: "staff_members");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "specialties");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "schedule_blocks");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "rooms");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "refresh_tokens");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "professionals");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "professional_types");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "professional_absences");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "outbound_messages");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "message_templates");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "inventory_items");

            migrationBuilder.DropColumn(
                name: "active",
                table: "institutions");

            migrationBuilder.DropColumn(
                name: "created_at",
                table: "institutions");

            migrationBuilder.DropColumn(
                name: "next_record_number",
                table: "institutions");

            migrationBuilder.DropColumn(
                name: "slug",
                table: "institutions");

            migrationBuilder.DropColumn(
                name: "time_zone",
                table: "institutions");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "financial_payments");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "clinical_records");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "clinical_encounters");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "clinical_attachments");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "archive_tags");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "archive_categories");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "access_roles");

            migrationBuilder.DropColumn(
                name: "institution_id",
                table: "access_requests");

            migrationBuilder.CreateSequence<int>(
                name: "patient_record_number_seq");

            migrationBuilder.AddColumn<Guid>(
                name: "professional_id",
                table: "users",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "role",
                table: "users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<int>(
                name: "record_number",
                table: "patients",
                type: "integer",
                nullable: false,
                defaultValueSql: "nextval('patient_record_number_seq')",
                oldClrType: typeof(int),
                oldType: "integer");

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
                name: "ix_users_professional_id",
                table: "users",
                column: "professional_id",
                unique: true,
                filter: "professional_id IS NOT NULL");

            migrationBuilder.Sql("""
                UPDATE users u SET role = m.role, professional_id = m.professional_id,
                    status = CASE WHEN m.status = 'inactive' AND u.status = 'active' THEN 'inactive' ELSE u.status END
                FROM mc01_members m WHERE m.user_id = u.id;
                UPDATE users SET role = 'recepcion' WHERE role = '';
                INSERT INTO user_access_roles (user_id, access_role_id)
                SELECT m.user_id, r.access_role_id FROM mc01_member_roles r JOIN mc01_members m ON m.id = r.staff_member_id;
                SELECT setval('patient_record_number_seq', GREATEST((SELECT COALESCE(max(record_number), 0) FROM patients), 1));
                DROP TABLE mc01_members;
                DROP TABLE mc01_member_roles;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_role",
                table: "users",
                sql: "role IN ('admin', 'recepcion', 'medico')");

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_document",
                table: "staff_members",
                columns: new[] { "document_type", "document_number" },
                unique: true,
                filter: "document_number <> ''");

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_user_id",
                table: "staff_members",
                column: "user_id",
                unique: true,
                filter: "user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_specialties_normalized_name",
                table: "specialties",
                column: "normalized_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rooms_name_active",
                table: "rooms",
                column: "name",
                unique: true,
                filter: "active");

            migrationBuilder.CreateIndex(
                name: "ix_professional_types_normalized_name",
                table: "professional_types",
                column: "normalized_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_patients_record_number",
                table: "patients",
                column: "record_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_message_templates_type_channel",
                table: "message_templates",
                columns: new[] { "type", "channel" },
                unique: true);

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
                name: "ix_access_requests_open_email",
                table: "access_requests",
                column: "email",
                unique: true,
                filter: "status <> 'created'");

            migrationBuilder.CreateIndex(
                name: "ix_user_access_roles_access_role_id",
                table: "user_access_roles",
                column: "access_role_id");

            migrationBuilder.AddForeignKey(
                name: "fk_users_professionals_professional_id",
                table: "users",
                column: "professional_id",
                principalTable: "professionals",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
