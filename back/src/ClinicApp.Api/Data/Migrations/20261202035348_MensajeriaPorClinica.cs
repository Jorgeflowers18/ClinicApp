using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class MensajeriaPorClinica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "institution_email_settings",
                columns: table => new
                {
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mode = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false, defaultValue: "plataforma"),
                    smtp_host = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, defaultValue: ""),
                    smtp_port = table.Column<int>(type: "integer", nullable: false, defaultValue: 587),
                    smtp_username = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, defaultValue: ""),
                    smtp_password_protected = table.Column<string>(type: "text", nullable: true),
                    from_address = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false, defaultValue: ""),
                    from_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false, defaultValue: ""),
                    reply_to = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false, defaultValue: ""),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_institution_email_settings", x => x.institution_id);
                    table.CheckConstraint("ck_institution_email_settings_mode", "mode IN ('plataforma', 'smtp', 'apagado')");
                    table.CheckConstraint("ck_institution_email_settings_port", "smtp_port BETWEEN 1 AND 65535");
                    table.ForeignKey(
                        name: "fk_institution_email_settings_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_institution_email_settings_users_updated_by_user_id",
                        column: x => x.updated_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "institution_whatsapp_settings",
                columns: table => new
                {
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    api_version = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    phone_number_id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    business_account_id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    access_token_protected = table.Column<string>(type: "text", nullable: true),
                    app_secret_protected = table.Column<string>(type: "text", nullable: true),
                    verify_token_protected = table.Column<string>(type: "text", nullable: true),
                    webhook_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    last_webhook_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_institution_whatsapp_settings", x => x.institution_id);
                    table.ForeignKey(
                        name: "fk_institution_whatsapp_settings_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_institution_whatsapp_settings_users_updated_by_user_id",
                        column: x => x.updated_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_institution_email_settings_updated_by_user_id",
                table: "institution_email_settings",
                column: "updated_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_institution_whatsapp_settings_phone_number_id",
                table: "institution_whatsapp_settings",
                column: "phone_number_id",
                unique: true,
                filter: "phone_number_id <> ''");

            migrationBuilder.CreateIndex(
                name: "ix_institution_whatsapp_settings_updated_by_user_id",
                table: "institution_whatsapp_settings",
                column: "updated_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_institution_whatsapp_settings_webhook_key",
                table: "institution_whatsapp_settings",
                column: "webhook_key",
                unique: true);

            // MC-04: cada clínica empieza con el correo de la plataforma (D5) y sin WhatsApp. El WhatsApp del .env se
            // copia al arrancar (ChannelSettingsImport, D7): sus secretos se cifran con las llaves del servidor.
            migrationBuilder.Sql("""
                INSERT INTO institution_email_settings (institution_id, mode, updated_at)
                SELECT id, 'plataforma', now() FROM institutions
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "institution_email_settings");

            migrationBuilder.DropTable(
                name: "institution_whatsapp_settings");
        }
    }
}
