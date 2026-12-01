using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CanalWhatsApp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_outbound_messages_appointment_id_type_appointment_start",
                table: "outbound_messages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_outbound_messages_status",
                table: "outbound_messages");

            migrationBuilder.AddColumn<DateTime>(
                name: "notifications_consent_at",
                table: "patients",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "contingency_rule_id",
                table: "outbound_messages",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "delivered_at",
                table: "outbound_messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "fallback_of_id",
                table: "outbound_messages",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "parameters",
                table: "outbound_messages",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_template_language",
                table: "outbound_messages",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_template_name",
                table: "outbound_messages",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "read_at",
                table: "outbound_messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_language",
                table: "message_templates",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_status",
                table: "message_templates",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_status_reason",
                table: "message_templates",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "provider_synced_at",
                table: "message_templates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_template_name",
                table: "message_templates",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "message_contingency_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    primary_channel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    fallback_channel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    trigger = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    message_type = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: true),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_message_contingency_rules", x => x.id);
                    table.CheckConstraint("ck_message_contingency_rules_channels", "primary_channel <> fallback_channel");
                    table.CheckConstraint("ck_message_contingency_rules_trigger", "trigger IN ('fallo_envio', 'sin_destinatario', 'plantilla_no_disponible')");
                    table.CheckConstraint("ck_message_contingency_rules_type", "message_type IN ('confirmacion_cita', 'recordatorio_cita', 'reprogramacion_cita', 'cancelacion_cita', 'recuperacion_contrasena', 'invitacion')");
                    table.ForeignKey(
                        name: "fk_message_contingency_rules_message_channels_fallback_channel",
                        column: x => x.fallback_channel,
                        principalTable: "message_channels",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_message_contingency_rules_message_channels_primary_channel",
                        column: x => x.primary_channel,
                        principalTable: "message_channels",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "message_contingency_rules",
                columns: new[] { "id", "active", "created_at", "description", "fallback_channel", "message_type", "primary_channel", "trigger" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8000-0000000000c1"), true, new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Utc), "Si WhatsApp no entrega el mensaje, se envía por correo.", "email", null, "whatsapp", "fallo_envio" },
                    { new Guid("00000000-0000-7000-8000-0000000000c2"), true, new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Utc), "Si el paciente no tiene un celular válido, se envía por correo.", "email", null, "whatsapp", "sin_destinatario" },
                    { new Guid("00000000-0000-7000-8000-0000000000c3"), true, new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Utc), "Si la plantilla de WhatsApp no está aprobada y activa, se envía por correo.", "email", null, "whatsapp", "plantilla_no_disponible" }
                });

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e1"),
                columns: new[] { "provider_language", "provider_status", "provider_status_reason", "provider_synced_at", "provider_template_name" },
                values: new object[] { null, null, null, null, null });

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e2"),
                columns: new[] { "provider_language", "provider_status", "provider_status_reason", "provider_synced_at", "provider_template_name" },
                values: new object[] { null, null, null, null, null });

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e3"),
                columns: new[] { "provider_language", "provider_status", "provider_status_reason", "provider_synced_at", "provider_template_name" },
                values: new object[] { null, null, null, null, null });

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e4"),
                columns: new[] { "provider_language", "provider_status", "provider_status_reason", "provider_synced_at", "provider_template_name" },
                values: new object[] { null, null, null, null, null });

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e5"),
                columns: new[] { "provider_language", "provider_status", "provider_status_reason", "provider_synced_at", "provider_template_name" },
                values: new object[] { null, null, null, null, null });

            migrationBuilder.UpdateData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000e6"),
                columns: new[] { "provider_language", "provider_status", "provider_status_reason", "provider_synced_at", "provider_template_name" },
                values: new object[] { null, null, null, null, null });

            migrationBuilder.InsertData(
                table: "message_templates",
                columns: new[] { "id", "active", "body", "channel", "editable", "name", "provider_language", "provider_status", "provider_status_reason", "provider_synced_at", "provider_template_name", "subject", "type", "updated_at", "updated_by_user_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8000-0000000000f1"), false, "Hola {{1}}, tu cita en {{2}} quedó agendada para el {{3}} a las {{4}} con {{5}}. Si necesitas reprogramar, contáctanos con anticipación.", "whatsapp", true, "Confirmación de cita · WhatsApp", "es", "sin_configurar", null, null, "clinicapp_confirmacion_cita", null, "confirmacion_cita", new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { new Guid("00000000-0000-7000-8000-0000000000f2"), false, "Hola {{1}}, te recordamos tu cita en {{2}} el {{3}} a las {{4}} con {{5}}. ¡Te esperamos!", "whatsapp", true, "Recordatorio de cita · WhatsApp", "es", "sin_configurar", null, null, "clinicapp_recordatorio_cita", null, "recordatorio_cita", new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { new Guid("00000000-0000-7000-8000-0000000000f3"), false, "Hola {{1}}, tu cita en {{2}} cambió. Antes: {{3}} a las {{4}}. Ahora: {{5}} a las {{6}} con {{7}}.", "whatsapp", true, "Cambio de horario · WhatsApp", "es", "sin_configurar", null, null, "clinicapp_reprogramacion_cita", null, "reprogramacion_cita", new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { new Guid("00000000-0000-7000-8000-0000000000f4"), false, "Hola {{1}}, te confirmamos que tu cita del {{2}} a las {{3}} con {{4}} en {{5}} fue cancelada.", "whatsapp", true, "Cancelación de cita · WhatsApp", "es", "sin_configurar", null, null, "clinicapp_cancelacion_cita", null, "cancelacion_cita", new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Utc), null }
                });

            migrationBuilder.InsertData(
                table: "message_template_variables",
                columns: new[] { "position", "template_id", "variable_token" },
                values: new object[,]
                {
                    { 1, new Guid("00000000-0000-7000-8000-0000000000f1"), "[nombre del cliente]" },
                    { 2, new Guid("00000000-0000-7000-8000-0000000000f1"), "[nombre de la clínica]" },
                    { 3, new Guid("00000000-0000-7000-8000-0000000000f1"), "[fecha de la cita]" },
                    { 4, new Guid("00000000-0000-7000-8000-0000000000f1"), "[hora de la cita]" },
                    { 5, new Guid("00000000-0000-7000-8000-0000000000f1"), "[profesional]" },
                    { 1, new Guid("00000000-0000-7000-8000-0000000000f2"), "[nombre del cliente]" },
                    { 2, new Guid("00000000-0000-7000-8000-0000000000f2"), "[nombre de la clínica]" },
                    { 3, new Guid("00000000-0000-7000-8000-0000000000f2"), "[fecha de la cita]" },
                    { 4, new Guid("00000000-0000-7000-8000-0000000000f2"), "[hora de la cita]" },
                    { 5, new Guid("00000000-0000-7000-8000-0000000000f2"), "[profesional]" },
                    { 1, new Guid("00000000-0000-7000-8000-0000000000f3"), "[nombre del cliente]" },
                    { 2, new Guid("00000000-0000-7000-8000-0000000000f3"), "[nombre de la clínica]" },
                    { 3, new Guid("00000000-0000-7000-8000-0000000000f3"), "[fecha anterior]" },
                    { 4, new Guid("00000000-0000-7000-8000-0000000000f3"), "[hora anterior]" },
                    { 5, new Guid("00000000-0000-7000-8000-0000000000f3"), "[fecha de la cita]" },
                    { 6, new Guid("00000000-0000-7000-8000-0000000000f3"), "[hora de la cita]" },
                    { 7, new Guid("00000000-0000-7000-8000-0000000000f3"), "[profesional]" },
                    { 1, new Guid("00000000-0000-7000-8000-0000000000f4"), "[nombre del cliente]" },
                    { 2, new Guid("00000000-0000-7000-8000-0000000000f4"), "[fecha de la cita]" },
                    { 3, new Guid("00000000-0000-7000-8000-0000000000f4"), "[hora de la cita]" },
                    { 4, new Guid("00000000-0000-7000-8000-0000000000f4"), "[profesional]" },
                    { 5, new Guid("00000000-0000-7000-8000-0000000000f4"), "[nombre de la clínica]" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_appointment_id_type_appointment_start",
                table: "outbound_messages",
                columns: new[] { "appointment_id", "type", "appointment_start" },
                unique: true,
                filter: "appointment_id IS NOT NULL AND status <> 'descartada' AND fallback_of_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_contingency_rule_id",
                table: "outbound_messages",
                column: "contingency_rule_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_fallback_of_id",
                table: "outbound_messages",
                column: "fallback_of_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbound_messages_status",
                table: "outbound_messages",
                sql: "status IN ('pendiente', 'enviada', 'entregada', 'leida', 'fallida', 'descartada')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_message_templates_provider_status",
                table: "message_templates",
                sql: "provider_status IN ('sin_configurar', 'pendiente', 'aprobada', 'rechazada', 'pausada', 'desactivada', 'no_coincide')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_message_templates_whatsapp_active",
                table: "message_templates",
                sql: "channel <> 'whatsapp' OR NOT active OR provider_status = 'aprobada'");

            migrationBuilder.CreateIndex(
                name: "ix_message_contingency_rules_fallback_channel",
                table: "message_contingency_rules",
                column: "fallback_channel");

            migrationBuilder.CreateIndex(
                name: "ix_message_contingency_rules_primary_channel_trigger_message_t",
                table: "message_contingency_rules",
                columns: new[] { "primary_channel", "trigger", "message_type" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddForeignKey(
                name: "fk_outbound_messages_message_contingency_rules_contingency_rul",
                table: "outbound_messages",
                column: "contingency_rule_id",
                principalTable: "message_contingency_rules",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_outbound_messages_outbound_messages_fallback_of_id",
                table: "outbound_messages",
                column: "fallback_of_id",
                principalTable: "outbound_messages",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Antes de volver a MSG-02: los estados de WhatsApp pasan a "enviada" (el check vuelve sin ellos) y los
            // mensajes dejan de apuntar a las plantillas de WhatsApp, que se borran. Las copias por correo de un
            // WhatsApp fallido repiten (cita, tipo, hora): si hay alguna, el índice único de MSG-02 no se puede volver a
            // crear y esta reversión falla (no se borran mensajes).
            migrationBuilder.Sql("""
                UPDATE outbound_messages SET status = 'enviada' WHERE status IN ('entregada', 'leida');
                UPDATE outbound_messages SET template_id = NULL
                WHERE template_id IN (SELECT id FROM message_templates WHERE channel = 'whatsapp');
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_outbound_messages_message_contingency_rules_contingency_rul",
                table: "outbound_messages");

            migrationBuilder.DropForeignKey(
                name: "fk_outbound_messages_outbound_messages_fallback_of_id",
                table: "outbound_messages");

            migrationBuilder.DropTable(
                name: "message_contingency_rules");

            migrationBuilder.DropIndex(
                name: "ix_outbound_messages_appointment_id_type_appointment_start",
                table: "outbound_messages");

            migrationBuilder.DropIndex(
                name: "ix_outbound_messages_contingency_rule_id",
                table: "outbound_messages");

            migrationBuilder.DropIndex(
                name: "ix_outbound_messages_fallback_of_id",
                table: "outbound_messages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_outbound_messages_status",
                table: "outbound_messages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_message_templates_provider_status",
                table: "message_templates");

            migrationBuilder.DropCheckConstraint(
                name: "ck_message_templates_whatsapp_active",
                table: "message_templates");

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 1, new Guid("00000000-0000-7000-8000-0000000000f1") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 2, new Guid("00000000-0000-7000-8000-0000000000f1") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 3, new Guid("00000000-0000-7000-8000-0000000000f1") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 4, new Guid("00000000-0000-7000-8000-0000000000f1") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 5, new Guid("00000000-0000-7000-8000-0000000000f1") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 1, new Guid("00000000-0000-7000-8000-0000000000f2") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 2, new Guid("00000000-0000-7000-8000-0000000000f2") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 3, new Guid("00000000-0000-7000-8000-0000000000f2") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 4, new Guid("00000000-0000-7000-8000-0000000000f2") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 5, new Guid("00000000-0000-7000-8000-0000000000f2") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 1, new Guid("00000000-0000-7000-8000-0000000000f3") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 2, new Guid("00000000-0000-7000-8000-0000000000f3") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 3, new Guid("00000000-0000-7000-8000-0000000000f3") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 4, new Guid("00000000-0000-7000-8000-0000000000f3") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 5, new Guid("00000000-0000-7000-8000-0000000000f3") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 6, new Guid("00000000-0000-7000-8000-0000000000f3") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 7, new Guid("00000000-0000-7000-8000-0000000000f3") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 1, new Guid("00000000-0000-7000-8000-0000000000f4") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 2, new Guid("00000000-0000-7000-8000-0000000000f4") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 3, new Guid("00000000-0000-7000-8000-0000000000f4") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 4, new Guid("00000000-0000-7000-8000-0000000000f4") });

            migrationBuilder.DeleteData(
                table: "message_template_variables",
                keyColumns: new[] { "position", "template_id" },
                keyValues: new object[] { 5, new Guid("00000000-0000-7000-8000-0000000000f4") });

            migrationBuilder.DeleteData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000f1"));

            migrationBuilder.DeleteData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000f2"));

            migrationBuilder.DeleteData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000f3"));

            migrationBuilder.DeleteData(
                table: "message_templates",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-0000000000f4"));

            migrationBuilder.DropColumn(
                name: "notifications_consent_at",
                table: "patients");

            migrationBuilder.DropColumn(
                name: "contingency_rule_id",
                table: "outbound_messages");

            migrationBuilder.DropColumn(
                name: "delivered_at",
                table: "outbound_messages");

            migrationBuilder.DropColumn(
                name: "fallback_of_id",
                table: "outbound_messages");

            migrationBuilder.DropColumn(
                name: "parameters",
                table: "outbound_messages");

            migrationBuilder.DropColumn(
                name: "provider_template_language",
                table: "outbound_messages");

            migrationBuilder.DropColumn(
                name: "provider_template_name",
                table: "outbound_messages");

            migrationBuilder.DropColumn(
                name: "read_at",
                table: "outbound_messages");

            migrationBuilder.DropColumn(
                name: "provider_language",
                table: "message_templates");

            migrationBuilder.DropColumn(
                name: "provider_status",
                table: "message_templates");

            migrationBuilder.DropColumn(
                name: "provider_status_reason",
                table: "message_templates");

            migrationBuilder.DropColumn(
                name: "provider_synced_at",
                table: "message_templates");

            migrationBuilder.DropColumn(
                name: "provider_template_name",
                table: "message_templates");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_appointment_id_type_appointment_start",
                table: "outbound_messages",
                columns: new[] { "appointment_id", "type", "appointment_start" },
                unique: true,
                filter: "appointment_id IS NOT NULL AND status <> 'descartada'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbound_messages_status",
                table: "outbound_messages",
                sql: "status IN ('pendiente', 'enviada', 'fallida', 'descartada')");
        }
    }
}
