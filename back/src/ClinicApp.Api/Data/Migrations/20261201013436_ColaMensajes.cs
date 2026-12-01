using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ColaMensajes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // MSG-01 (C1): notification_logs pasa a outbound_messages CONSERVANDO sus filas. Se crea la tabla nueva, se
            // copian los datos (appointment_start sale de la cita y next_attempt_at de created_at) y se borra la vieja.
            migrationBuilder.CreateTable(
                name: "message_channels",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    in_use = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_message_channels", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "outbound_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    appointment_start = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    type = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    channel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    recipient = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    provider_message_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    error_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbound_messages", x => x.id);
                    table.CheckConstraint("ck_outbound_messages_recipient", "(patient_id IS NULL) <> (user_id IS NULL)");
                    table.CheckConstraint("ck_outbound_messages_status", "status IN ('pendiente', 'enviada', 'fallida', 'descartada')");
                    table.CheckConstraint("ck_outbound_messages_type", "type IN ('confirmacion_cita', 'recordatorio_cita', 'reprogramacion_cita', 'cancelacion_cita', 'recuperacion_contrasena', 'invitacion')");
                    table.ForeignKey(
                        name: "fk_outbound_messages_appointments_appointment_id",
                        column: x => x.appointment_id,
                        principalTable: "appointments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_outbound_messages_message_channels_channel",
                        column: x => x.channel,
                        principalTable: "message_channels",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_outbound_messages_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_outbound_messages_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "message_channels",
                columns: new[] { "code", "description", "in_use", "name", "sort_order" },
                values: new object[,]
                {
                    { "email", "Correos a pacientes y al personal, por SMTP.", true, "Correo", 1 },
                    { "sms", "Ya no se usa: solo por el historial.", false, "SMS", 3 },
                    { "whatsapp", "Avisos de citas a pacientes, con plantillas aprobadas por Meta.", true, "WhatsApp", 2 }
                });

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_appointment_id_type_appointment_start",
                table: "outbound_messages",
                columns: new[] { "appointment_id", "type", "appointment_start" },
                unique: true,
                filter: "appointment_id IS NOT NULL AND status <> 'descartada'");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_channel",
                table: "outbound_messages",
                column: "channel");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_patient_id",
                table: "outbound_messages",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_provider_message_id",
                table: "outbound_messages",
                column: "provider_message_id",
                unique: true,
                filter: "provider_message_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_sent_at",
                table: "outbound_messages",
                column: "sent_at");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_status_next_attempt_at",
                table: "outbound_messages",
                columns: new[] { "status", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_user_id",
                table: "outbound_messages",
                column: "user_id");

            migrationBuilder.Sql("""
                INSERT INTO outbound_messages (id, patient_id, appointment_id, appointment_start, type, channel, status, recipient,
                    message, attempts, next_attempt_at, error, created_at, sent_at)
                SELECT n.id, n.patient_id, n.appointment_id, a.start, n.type, n.channel, n.status, n.recipient,
                    n.message, n.attempts, n.created_at, n.error, n.created_at, n.sent_at
                FROM notification_logs n
                LEFT JOIN appointments a ON a.id = n.appointment_id;
                """);

            migrationBuilder.DropTable(
                name: "notification_logs");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "notification_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    channel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    message = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    type = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_logs", x => x.id);
                    table.CheckConstraint("ck_notification_logs_channel", "channel IN ('email', 'sms', 'whatsapp')");
                    table.CheckConstraint("ck_notification_logs_status", "status IN ('pendiente', 'enviada', 'fallida')");
                    table.CheckConstraint("ck_notification_logs_type", "type IN ('recordatorio_cita', 'confirmacion_cita', 'cancelacion_cita')");
                    table.ForeignKey(
                        name: "fk_notification_logs_appointments_appointment_id",
                        column: x => x.appointment_id,
                        principalTable: "appointments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_notification_logs_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_notification_logs_appointment_id_type",
                table: "notification_logs",
                columns: new[] { "appointment_id", "type" },
                unique: true,
                filter: "appointment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_notification_logs_patient_id",
                table: "notification_logs",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_notification_logs_sent_at",
                table: "notification_logs",
                column: "sent_at");

            migrationBuilder.CreateIndex(
                name: "ix_notification_logs_status_created_at",
                table: "notification_logs",
                columns: new[] { "status", "created_at" });

            // Vuelven solo las filas que caben en la tabla vieja: avisos de citas a pacientes, sin los estados nuevos.
            migrationBuilder.Sql("""
                INSERT INTO notification_logs (id, patient_id, appointment_id, type, channel, status, recipient, message,
                    attempts, error, created_at, sent_at)
                SELECT id, patient_id, appointment_id, type, channel, status, recipient, left(message, 1200),
                    attempts, error, created_at, sent_at
                FROM outbound_messages
                WHERE patient_id IS NOT NULL
                  AND type IN ('recordatorio_cita', 'confirmacion_cita', 'cancelacion_cita')
                  AND status IN ('pendiente', 'enviada', 'fallida')
                ON CONFLICT DO NOTHING;
                """);

            migrationBuilder.DropTable(
                name: "outbound_messages");

            migrationBuilder.DropTable(
                name: "message_channels");
        }
    }
}
