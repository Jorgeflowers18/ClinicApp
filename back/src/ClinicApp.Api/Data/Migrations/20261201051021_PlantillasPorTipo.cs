using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlantillasPorTipo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "template_id",
                table: "outbound_messages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "message_templates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    channel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    subject = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    editable = table.Column<bool>(type: "boolean", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_message_templates", x => x.id);
                    table.CheckConstraint("ck_message_templates_active", "editable OR active");
                    table.CheckConstraint("ck_message_templates_subject", "channel <> 'email' OR subject IS NOT NULL");
                    table.CheckConstraint("ck_message_templates_type", "type IN ('confirmacion_cita', 'recordatorio_cita', 'reprogramacion_cita', 'cancelacion_cita', 'recuperacion_contrasena', 'invitacion')");
                    table.ForeignKey(
                        name: "fk_message_templates_message_channels_channel",
                        column: x => x.channel,
                        principalTable: "message_channels",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_message_templates_users_updated_by_user_id",
                        column: x => x.updated_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "message_variables",
                columns: table => new
                {
                    token = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    label = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    example = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    fallback = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    scope = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_message_variables", x => x.token);
                    table.CheckConstraint("ck_message_variables_scope", "scope IN ('cita', 'reprogramacion', 'personal', 'todas')");
                });

            migrationBuilder.CreateTable(
                name: "message_template_variables",
                columns: table => new
                {
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    variable_token = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_message_template_variables", x => new { x.template_id, x.position });
                    table.ForeignKey(
                        name: "fk_message_template_variables_message_templates_template_id",
                        column: x => x.template_id,
                        principalTable: "message_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_message_template_variables_message_variables_variable_token",
                        column: x => x.variable_token,
                        principalTable: "message_variables",
                        principalColumn: "token",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "message_templates",
                columns: new[] { "id", "active", "body", "channel", "editable", "name", "subject", "type", "updated_at", "updated_by_user_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8000-0000000000e1"), true, "Hola [nombre del cliente], tu cita en [nombre de la clínica] quedó agendada para el [fecha de la cita] a las [hora de la cita] con [profesional]. Si necesitas reprogramar, contáctanos con anticipación.", "email", true, "Confirmación de cita · Correo", "Tu cita en [nombre de la clínica]", "confirmacion_cita", new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { new Guid("00000000-0000-7000-8000-0000000000e2"), true, "Hola [nombre del cliente], te escribimos desde [nombre de la clínica] para recordarte tu cita del [fecha de la cita] a las [hora de la cita] con [profesional]. Si necesitas reprogramar, contáctanos con anticipación. ¡Te esperamos!", "email", true, "Recordatorio de cita · Correo", "Recordatorio de tu cita", "recordatorio_cita", new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { new Guid("00000000-0000-7000-8000-0000000000e3"), true, "Hola [nombre del cliente], tu cita en [nombre de la clínica] cambió. Antes: [fecha anterior] a las [hora anterior]. Ahora: [fecha de la cita] a las [hora de la cita] con [profesional].", "email", true, "Cambio de horario · Correo", "Tu cita cambió de horario", "reprogramacion_cita", new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { new Guid("00000000-0000-7000-8000-0000000000e4"), true, "Hola [nombre del cliente], te confirmamos que tu cita del [fecha de la cita] a las [hora de la cita] con [profesional] en [nombre de la clínica] fue cancelada.", "email", true, "Cancelación de cita · Correo", "Tu cita fue cancelada", "cancelacion_cita", new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { new Guid("00000000-0000-7000-8000-0000000000e5"), true, "Hola, [nombre del usuario]:\n\nPara elegir una contraseña nueva, abre este enlace (vale [vigencia]):\n[enlace]\n\nSi no lo pediste, ignora este correo.", "email", false, "Recuperación de contraseña · Correo", "Restablecer tu contraseña de ClinicApp", "recuperacion_contrasena", new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { new Guid("00000000-0000-7000-8000-0000000000e6"), true, "Hola, [nombre del usuario]:\n\nTe dieron acceso a ClinicApp en [nombre de la clínica]. Para elegir tu contraseña, abre este enlace (vale [vigencia]):\n[enlace]\n\nSi no esperabas este correo, ignóralo.", "email", false, "Invitación · Correo", "Tu acceso a ClinicApp", "invitacion", new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Utc), null }
                });

            migrationBuilder.InsertData(
                table: "message_variables",
                columns: new[] { "token", "example", "fallback", "label", "scope", "sort_order", "source" },
                values: new object[,]
                {
                    { "[consultorio]", "Consultorio 1", "por confirmar", "Consultorio", "cita", 7, "Consultorio de la cita" },
                    { "[enlace]", "https://clinicapp.ec/restablecer?token=…", null, "Enlace", "personal", 12, "Enlace para elegir la contraseña" },
                    { "[especialidad]", "Ortodoncia", "", "Especialidad", "cita", 6, "Especialidades del profesional de la cita" },
                    { "[fecha anterior]", "10 de septiembre", null, "Fecha anterior", "reprogramacion", 9, "Fecha de la cita que el paciente conocía, antes del cambio" },
                    { "[fecha de la cita]", "12 de septiembre", null, "Fecha de la cita", "cita", 3, "Fecha de inicio de la cita, en la hora de la clínica" },
                    { "[hora anterior]", "3:30 pm", null, "Hora anterior", "reprogramacion", 10, "Hora de la cita que el paciente conocía, antes del cambio" },
                    { "[hora de la cita]", "10:00 am", null, "Hora de la cita", "cita", 4, "Hora de inicio de la cita, en la hora de la clínica" },
                    { "[nombre de la clínica]", "Clínica Sonrisas", "la clínica", "Nombre de la clínica", "todas", 1, "Nombre del perfil institucional" },
                    { "[nombre del cliente]", "María González", null, "Nombre del cliente", "cita", 2, "Nombres y apellidos del paciente" },
                    { "[nombre del usuario]", "Ana Torres", null, "Nombre del usuario", "personal", 11, "Nombre de la cuenta del personal" },
                    { "[profesional]", "Dra. Carla Ríos", null, "Profesional", "cita", 5, "Nombre del profesional de la cita" },
                    { "[tratamiento]", "Limpieza dental", "por confirmar", "Tratamiento", "cita", 8, "Tratamiento de la cita" },
                    { "[vigencia]", "60 minutos", null, "Vigencia", "personal", 13, "Cuánto vale el enlace" }
                });

            migrationBuilder.InsertData(
                table: "message_template_variables",
                columns: new[] { "position", "template_id", "variable_token" },
                values: new object[,]
                {
                    { 1, new Guid("00000000-0000-7000-8000-0000000000e1"), "[nombre de la clínica]" },
                    { 2, new Guid("00000000-0000-7000-8000-0000000000e1"), "[nombre del cliente]" },
                    { 3, new Guid("00000000-0000-7000-8000-0000000000e1"), "[fecha de la cita]" },
                    { 4, new Guid("00000000-0000-7000-8000-0000000000e1"), "[hora de la cita]" },
                    { 5, new Guid("00000000-0000-7000-8000-0000000000e1"), "[profesional]" },
                    { 1, new Guid("00000000-0000-7000-8000-0000000000e2"), "[nombre del cliente]" },
                    { 2, new Guid("00000000-0000-7000-8000-0000000000e2"), "[nombre de la clínica]" },
                    { 3, new Guid("00000000-0000-7000-8000-0000000000e2"), "[fecha de la cita]" },
                    { 4, new Guid("00000000-0000-7000-8000-0000000000e2"), "[hora de la cita]" },
                    { 5, new Guid("00000000-0000-7000-8000-0000000000e2"), "[profesional]" },
                    { 1, new Guid("00000000-0000-7000-8000-0000000000e3"), "[nombre del cliente]" },
                    { 2, new Guid("00000000-0000-7000-8000-0000000000e3"), "[nombre de la clínica]" },
                    { 3, new Guid("00000000-0000-7000-8000-0000000000e3"), "[fecha anterior]" },
                    { 4, new Guid("00000000-0000-7000-8000-0000000000e3"), "[hora anterior]" },
                    { 5, new Guid("00000000-0000-7000-8000-0000000000e3"), "[fecha de la cita]" },
                    { 6, new Guid("00000000-0000-7000-8000-0000000000e3"), "[hora de la cita]" },
                    { 7, new Guid("00000000-0000-7000-8000-0000000000e3"), "[profesional]" },
                    { 1, new Guid("00000000-0000-7000-8000-0000000000e4"), "[nombre del cliente]" },
                    { 2, new Guid("00000000-0000-7000-8000-0000000000e4"), "[fecha de la cita]" },
                    { 3, new Guid("00000000-0000-7000-8000-0000000000e4"), "[hora de la cita]" },
                    { 4, new Guid("00000000-0000-7000-8000-0000000000e4"), "[profesional]" },
                    { 5, new Guid("00000000-0000-7000-8000-0000000000e4"), "[nombre de la clínica]" },
                    { 1, new Guid("00000000-0000-7000-8000-0000000000e5"), "[nombre del usuario]" },
                    { 2, new Guid("00000000-0000-7000-8000-0000000000e5"), "[vigencia]" },
                    { 3, new Guid("00000000-0000-7000-8000-0000000000e5"), "[enlace]" },
                    { 1, new Guid("00000000-0000-7000-8000-0000000000e6"), "[nombre del usuario]" },
                    { 2, new Guid("00000000-0000-7000-8000-0000000000e6"), "[nombre de la clínica]" },
                    { 3, new Guid("00000000-0000-7000-8000-0000000000e6"), "[vigencia]" },
                    { 4, new Guid("00000000-0000-7000-8000-0000000000e6"), "[enlace]" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_template_id",
                table: "outbound_messages",
                column: "template_id");

            migrationBuilder.CreateIndex(
                name: "ix_message_template_variables_variable_token",
                table: "message_template_variables",
                column: "variable_token");

            migrationBuilder.CreateIndex(
                name: "ix_message_templates_channel",
                table: "message_templates",
                column: "channel");

            migrationBuilder.CreateIndex(
                name: "ix_message_templates_type_channel",
                table: "message_templates",
                columns: new[] { "type", "channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_message_templates_updated_by_user_id",
                table: "message_templates",
                column: "updated_by_user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_outbound_messages_message_templates_template_id",
                table: "outbound_messages",
                column: "template_id",
                principalTable: "message_templates",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // P10: el texto que tenía la clínica en la plantilla única pasa al recordatorio por correo, con las
            // variantes con llaves convertidas a corchetes (P8). Después se recalculan sus variables (P6).
            migrationBuilder.Sql("""
                UPDATE message_templates AS t
                SET body = replace(replace(replace(replace(replace(replace(replace(replace(n.message,
                        '{nombre_paciente}', '[nombre del cliente]'),
                        '{nombre_institucion}', '[nombre de la clínica]'),
                        '{fecha_cita}', '[fecha de la cita]'),
                        '{hora_cita}', '[hora de la cita]'),
                        '{profesional}', '[profesional]'),
                        '{especialidad}', '[especialidad]'),
                        '{tratamiento}', '[tratamiento]'),
                        '{consultorio}', '[consultorio]'),
                    updated_at = n.updated_at,
                    updated_by_user_id = n.updated_by_user_id
                FROM (SELECT message, updated_at, updated_by_user_id FROM notification_templates ORDER BY updated_at DESC LIMIT 1) AS n
                WHERE t.id = '00000000-0000-7000-8000-0000000000e2';

                DELETE FROM message_template_variables WHERE template_id = '00000000-0000-7000-8000-0000000000e2';
                INSERT INTO message_template_variables (template_id, position, variable_token)
                SELECT t.id, row_number() OVER (ORDER BY strpos(coalesce(t.subject, '') || chr(10) || t.body, v.token)), v.token
                FROM message_templates AS t
                JOIN message_variables AS v ON strpos(coalesce(t.subject, '') || chr(10) || t.body, v.token) > 0
                WHERE t.id = '00000000-0000-7000-8000-0000000000e2';
                """);

            migrationBuilder.DropTable(
                name: "notification_templates");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "notification_templates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_templates", x => x.id);
                    table.ForeignKey(
                        name: "fk_notification_templates_users_updated_by_user_id",
                        column: x => x.updated_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.InsertData(
                table: "notification_templates",
                columns: new[] { "id", "message", "updated_at", "updated_by_user_id" },
                values: new object[] { new Guid("00000000-0000-7000-8000-0000000000d1"), "Hola [nombre del cliente], te escribimos desde [nombre de la clínica] para recordarte tu cita del [fecha de la cita] a las [hora de la cita] con [profesional]. Si necesitas reprogramar, contáctanos con anticipación. ¡Te esperamos!", new DateTime(2026, 11, 17, 0, 0, 0, 0, DateTimeKind.Utc), null });

            migrationBuilder.CreateIndex(
                name: "ix_notification_templates_updated_by_user_id",
                table: "notification_templates",
                column: "updated_by_user_id");

            // La plantilla única vuelve con el texto del recordatorio por correo (hasta 1000 caracteres).
            migrationBuilder.Sql("""
                UPDATE notification_templates AS n
                SET message = left(t.body, 1000), updated_at = t.updated_at, updated_by_user_id = t.updated_by_user_id
                FROM message_templates AS t
                WHERE t.id = '00000000-0000-7000-8000-0000000000e2' AND n.id = '00000000-0000-7000-8000-0000000000d1';
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_outbound_messages_message_templates_template_id",
                table: "outbound_messages");

            migrationBuilder.DropTable(
                name: "message_template_variables");

            migrationBuilder.DropTable(
                name: "message_templates");

            migrationBuilder.DropTable(
                name: "message_variables");

            migrationBuilder.DropIndex(
                name: "ix_outbound_messages_template_id",
                table: "outbound_messages");

            migrationBuilder.DropColumn(
                name: "template_id",
                table: "outbound_messages");

        }
    }
}
