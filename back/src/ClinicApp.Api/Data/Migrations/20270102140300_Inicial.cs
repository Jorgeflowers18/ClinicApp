using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:unaccent", ",,");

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
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    username = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    password_hash = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    password_set_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "active"),
                    active = table.Column<bool>(type: "boolean", nullable: false, computedColumnSql: "status = 'active'", stored: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_login_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    profile = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                    table.CheckConstraint("ck_users_status", "status IN ('active', 'inactive', 'blocked')");
                    table.CheckConstraint("ck_users_username_lowercase", "username = lower(username)");
                });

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

            migrationBuilder.CreateTable(
                name: "institutions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    slug = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    time_zone = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    next_record_number = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    subtitle = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    legal_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ruc = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    address = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    website = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    logo_text = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    logo_image = table.Column<string>(type: "text", nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    hours = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_institutions", x => x.id);
                    table.CheckConstraint("ck_institutions_next_record_number", "next_record_number >= 1");
                    table.CheckConstraint("ck_institutions_ruc", "ruc = '' OR ruc ~ '^[0-9]{13}$'");
                    table.CheckConstraint("ck_institutions_slug", "slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'");
                    table.ForeignKey(
                        name: "fk_institutions_users_updated_by_user_id",
                        column: x => x.updated_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "password_reset_tokens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_password_reset_tokens", x => x.id);
                    table.ForeignKey(
                        name: "fk_password_reset_tokens_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "access_roles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.CheckConstraint("ck_access_roles_builtin", "builtin IS NULL OR builtin IN ('admin', 'recepcion', 'medico', 'inventario')");
                    table.ForeignKey(
                        name: "fk_access_roles_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "archive_categories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    archived_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_archive_categories", x => x.id);
                    table.CheckConstraint("ck_archive_categories_color", "color IN ('neutral', 'cyan', 'violet', 'amber', 'green')");
                    table.ForeignKey(
                        name: "fk_archive_categories_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "archive_tags",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_archive_tags", x => x.id);
                    table.ForeignKey(
                        name: "fk_archive_tags_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "institution_branches",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    address = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    hours = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    is_main = table.Column<bool>(type: "boolean", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_institution_branches", x => x.id);
                    table.CheckConstraint("ck_institution_branches_main_active", "active OR NOT is_main");
                    table.ForeignKey(
                        name: "fk_institution_branches_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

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

            migrationBuilder.CreateTable(
                name: "inventory_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    category = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    min_stock = table.Column<int>(type: "integer", nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    supplier = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    stock = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inventory_items", x => x.id);
                    table.CheckConstraint("ck_inventory_items_kind", "kind IN ('consumible', 'instrumental')");
                    table.CheckConstraint("ck_inventory_items_min_stock", "min_stock >= 0");
                    table.CheckConstraint("ck_inventory_items_stock", "stock >= 0");
                    table.CheckConstraint("ck_inventory_items_unit_cost", "unit_cost >= 0");
                    table.ForeignKey(
                        name: "fk_inventory_items_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "message_templates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    channel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    subject = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    editable = table.Column<bool>(type: "boolean", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    provider_template_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    provider_language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    provider_status = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    provider_status_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    provider_synced_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_message_templates", x => x.id);
                    table.CheckConstraint("ck_message_templates_active", "editable OR active");
                    table.CheckConstraint("ck_message_templates_provider_status", "provider_status IN ('sin_configurar', 'pendiente', 'aprobada', 'rechazada', 'pausada', 'desactivada', 'no_coincide')");
                    table.CheckConstraint("ck_message_templates_subject", "channel <> 'email' OR subject IS NOT NULL");
                    table.CheckConstraint("ck_message_templates_type", "type IN ('confirmacion_cita', 'recordatorio_cita', 'reprogramacion_cita', 'cancelacion_cita', 'recuperacion_contrasena', 'invitacion')");
                    table.CheckConstraint("ck_message_templates_whatsapp_active", "channel <> 'whatsapp' OR NOT active OR provider_status = 'aprobada'");
                    table.ForeignKey(
                        name: "fk_message_templates_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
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
                name: "patients",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    record_number = table.Column<int>(type: "integer", nullable: false),
                    first_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    last_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    document_id = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    document_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    birth_date = table.Column<DateOnly>(type: "date", nullable: true),
                    gender = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    marital_status = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    occupation = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    company = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    nationality = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    address = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    city = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    notifications_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    notifications_consent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    emergency_contact_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    emergency_contact_relationship = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    emergency_contact_phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    insurance_provider = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    insurance_policy = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    consent_signed = table.Column<bool>(type: "boolean", nullable: false),
                    treatment_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    last_visit_at = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_patients", x => x.id);
                    table.CheckConstraint("ck_patients_document_type", "document_type IN ('', 'cedula', 'pasaporte', 'otro')");
                    table.CheckConstraint("ck_patients_gender", "gender IN ('femenino', 'masculino', 'otro')");
                    table.CheckConstraint("ck_patients_marital_status", "marital_status IN ('', 'soltero', 'casado', 'union_libre', 'divorciado', 'viudo')");
                    table.CheckConstraint("ck_patients_treatment_status", "treatment_status IN ('activo', 'en seguimiento', 'pendiente', 'inactivo')");
                    table.ForeignKey(
                        name: "fk_patients_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_patients_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_patients_users_deleted_by_user_id",
                        column: x => x.deleted_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_patients_users_updated_by_user_id",
                        column: x => x.updated_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "professional_types",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.ForeignKey(
                        name: "fk_professional_types_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "refresh_tokens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    replaced_by_token_id = table.Column<Guid>(type: "uuid", nullable: true),
                    persistent = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_refresh_tokens", x => x.id);
                    table.ForeignKey(
                        name: "fk_refresh_tokens_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_refresh_tokens_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "specialties",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.ForeignKey(
                        name: "fk_specialties_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "suppliers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    contact_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    address = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_suppliers", x => x.id);
                    table.ForeignKey(
                        name: "fk_suppliers_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "treatments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    category = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    duration_minutes = table.Column<int>(type: "integer", nullable: false),
                    price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_treatments", x => x.id);
                    table.ForeignKey(
                        name: "fk_treatments_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rooms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rooms", x => x.id);
                    table.ForeignKey(
                        name: "fk_rooms_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rooms_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inventory_stock",
                columns: table => new
                {
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock = table.Column<int>(type: "integer", nullable: false),
                    min_stock = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inventory_stock", x => new { x.item_id, x.branch_id });
                    table.CheckConstraint("ck_inventory_stock_min_stock", "min_stock >= 0");
                    table.CheckConstraint("ck_inventory_stock_stock", "stock >= 0");
                    table.ForeignKey(
                        name: "fk_inventory_stock_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inventory_stock_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inventory_stock_inventory_items_item_id",
                        column: x => x.item_id,
                        principalTable: "inventory_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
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

            migrationBuilder.CreateTable(
                name: "clinical_records",
                columns: table => new
                {
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    chart = table.Column<string>(type: "jsonb", nullable: true),
                    medical_background = table.Column<string>(type: "jsonb", nullable: false),
                    allergies_and_medication = table.Column<string>(type: "jsonb", nullable: false),
                    habits = table.Column<string>(type: "jsonb", nullable: false),
                    dental_background = table.Column<string>(type: "jsonb", nullable: false),
                    periodontal_background = table.Column<string>(type: "jsonb", nullable: false),
                    plan = table.Column<string>(type: "jsonb", nullable: false),
                    data_consent = table.Column<string>(type: "jsonb", nullable: false),
                    truth_declaration = table.Column<string>(type: "jsonb", nullable: false),
                    exam_requests = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clinical_records", x => x.patient_id);
                    table.ForeignKey(
                        name: "fk_clinical_records_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_clinical_records_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_clinical_records_users_updated_by_user_id",
                        column: x => x.updated_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "professionals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    specialty = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    professional_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    registration_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "ACTIVE"),
                    active = table.Column<bool>(type: "boolean", nullable: false, computedColumnSql: "status = 'ACTIVE'", stored: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_professionals", x => x.id);
                    table.CheckConstraint("ck_professionals_status", "status IN ('ACTIVE', 'INACTIVE', 'RETIRED')");
                    table.ForeignKey(
                        name: "fk_professionals_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_professionals_professional_types_professional_type_id",
                        column: x => x.professional_type_id,
                        principalTable: "professional_types",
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

            migrationBuilder.CreateTable(
                name: "purchase_orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_orders", x => x.id);
                    table.CheckConstraint("ck_purchase_orders_status", "status IN ('pendiente', 'recibida', 'cancelada')");
                    table.ForeignKey(
                        name: "fk_purchase_orders_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_orders_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_orders_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_orders_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "financial_payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    treatment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    observations = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    void_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    registered_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    voided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    voided_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_financial_payments", x => x.id);
                    table.CheckConstraint("ck_financial_payments_amount", "amount > 0");
                    table.CheckConstraint("ck_financial_payments_method", "method IN ('efectivo', 'transferencia', 'tarjeta_debito', 'tarjeta_credito', 'deposito', 'cheque', 'otros')");
                    table.CheckConstraint("ck_financial_payments_status", "status IN ('registrado', 'anulado', 'reversado')");
                    table.ForeignKey(
                        name: "fk_financial_payments_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_financial_payments_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_financial_payments_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_financial_payments_treatments_treatment_id",
                        column: x => x.treatment_id,
                        principalTable: "treatments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_financial_payments_users_registered_by_user_id",
                        column: x => x.registered_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_financial_payments_users_voided_by_user_id",
                        column: x => x.voided_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "treatment_consumptions",
                columns: table => new
                {
                    treatment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_treatment_consumptions", x => new { x.treatment_id, x.item_id });
                    table.CheckConstraint("ck_treatment_consumptions_quantity", "quantity >= 1");
                    table.ForeignKey(
                        name: "fk_treatment_consumptions_inventory_items_item_id",
                        column: x => x.item_id,
                        principalTable: "inventory_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_treatment_consumptions_treatments_treatment_id",
                        column: x => x.treatment_id,
                        principalTable: "treatments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "clinical_record_versions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    data = table.Column<string>(type: "jsonb", nullable: true),
                    saved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    saved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clinical_record_versions", x => x.id);
                    table.ForeignKey(
                        name: "fk_clinical_record_versions_clinical_records_patient_id",
                        column: x => x.patient_id,
                        principalTable: "clinical_records",
                        principalColumn: "patient_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_clinical_record_versions_users_saved_by_user_id",
                        column: x => x.saved_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "access_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    full_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    first_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    last_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    requested_username = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    institution = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reviewed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reviewed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    suggested_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    suggested_professional_id = table.Column<Guid>(type: "uuid", nullable: true),
                    linked_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_access_requests", x => x.id);
                    table.CheckConstraint("ck_access_requests_status", "status IN ('pending', 'reviewed', 'approved', 'rejected', 'created')");
                    table.ForeignKey(
                        name: "fk_access_requests_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_access_requests_professionals_suggested_professional_id",
                        column: x => x.suggested_professional_id,
                        principalTable: "professionals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_access_requests_users_linked_user_id",
                        column: x => x.linked_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_access_requests_users_reviewed_by_user_id",
                        column: x => x.reviewed_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_access_requests_users_suggested_user_id",
                        column: x => x.suggested_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "appointments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    treatment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    room_id = table.Column<Guid>(type: "uuid", nullable: true),
                    start = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    end = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    status_changed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    status_changed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_appointments", x => x.id);
                    table.CheckConstraint("ck_appointments_range", "\"end\" > start");
                    table.CheckConstraint("ck_appointments_status", "status IN ('programada', 'confirmada', 'cancelada', 'completada', 'no_asistio')");
                    table.ForeignKey(
                        name: "fk_appointments_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_appointments_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_appointments_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_appointments_professionals_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professionals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_appointments_rooms_room_id",
                        column: x => x.room_id,
                        principalTable: "rooms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_appointments_treatments_treatment_id",
                        column: x => x.treatment_id,
                        principalTable: "treatments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_appointments_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_appointments_users_status_changed_by_user_id",
                        column: x => x.status_changed_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "professional_absences",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                        name: "fk_professional_absences_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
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
                name: "schedule_blocks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: true),
                    room_id = table.Column<Guid>(type: "uuid", nullable: true),
                    start = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    end = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schedule_blocks", x => x.id);
                    table.CheckConstraint("ck_schedule_blocks_range", "\"end\" > start");
                    table.CheckConstraint("ck_schedule_blocks_target", "professional_id IS NOT NULL OR room_id IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_schedule_blocks_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_schedule_blocks_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_schedule_blocks_professionals_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professionals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_schedule_blocks_rooms_room_id",
                        column: x => x.room_id,
                        principalTable: "rooms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_schedule_blocks_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "staff_members",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: true),
                    first_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    last_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    document_type = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    document_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    phone = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "active"),
                    scope = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "clinica"),
                    last_selected_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_members", x => x.id);
                    table.CheckConstraint("ck_staff_members_account_or_professional", "user_id IS NOT NULL OR professional_id IS NOT NULL");
                    table.CheckConstraint("ck_staff_members_admin_scope", "scope = 'clinica' OR role <> 'admin'");
                    table.CheckConstraint("ck_staff_members_document_type", "document_type IN ('cedula', 'pasaporte', 'extranjero', 'ruc', 'otro')");
                    table.CheckConstraint("ck_staff_members_role", "role IN ('admin', 'recepcion', 'medico', 'inventario')");
                    table.CheckConstraint("ck_staff_members_scope", "scope IN ('clinica', 'sedes')");
                    table.CheckConstraint("ck_staff_members_status", "status IN ('active', 'inactive')");
                    table.ForeignKey(
                        name: "fk_staff_members_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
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
                name: "sterilization_cycles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    performed_at = table.Column<DateOnly>(type: "date", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    result = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    responsible_professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sterilization_cycles", x => x.id);
                    table.CheckConstraint("ck_sterilization_cycles_result", "result IN ('aprobado', 'fallido')");
                    table.ForeignKey(
                        name: "fk_sterilization_cycles_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sterilization_cycles_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sterilization_cycles_professionals_responsible_professional",
                        column: x => x.responsible_professional_id,
                        principalTable: "professionals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sterilization_cycles_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "treatment_assignments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    treatment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    total_sessions = table.Column<int>(type: "integer", nullable: false),
                    completed_sessions = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    tooth = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    source_encounter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_treatment_assignments", x => x.id);
                    table.CheckConstraint("ck_treatment_assignments_price", "price IS NULL OR price >= 0");
                    table.CheckConstraint("ck_treatment_assignments_sessions", "total_sessions >= 1 AND completed_sessions >= 0 AND completed_sessions <= total_sessions");
                    table.CheckConstraint("ck_treatment_assignments_status", "status IN ('en_progreso', 'completado', 'suspendido')");
                    table.ForeignKey(
                        name: "fk_treatment_assignments_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_treatment_assignments_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_treatment_assignments_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_treatment_assignments_professionals_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professionals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_treatment_assignments_treatments_treatment_id",
                        column: x => x.treatment_id,
                        principalTable: "treatments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_treatment_assignments_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "purchase_order_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    expiration_date = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_order_lines", x => x.id);
                    table.CheckConstraint("ck_purchase_order_lines_quantity", "quantity >= 1");
                    table.CheckConstraint("ck_purchase_order_lines_unit_cost", "unit_cost >= 0");
                    table.ForeignKey(
                        name: "fk_purchase_order_lines_inventory_items_item_id",
                        column: x => x.item_id,
                        principalTable: "inventory_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_order_lines_purchase_orders_purchase_order_id",
                        column: x => x.purchase_order_id,
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "stock_lots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    expiration_date = table.Column<DateOnly>(type: "date", nullable: true),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_lots", x => x.id);
                    table.CheckConstraint("ck_stock_lots_quantity", "quantity >= 0");
                    table.ForeignKey(
                        name: "fk_stock_lots_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_lots_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_lots_inventory_items_item_id",
                        column: x => x.item_id,
                        principalTable: "inventory_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_lots_purchase_orders_purchase_order_id",
                        column: x => x.purchase_order_id,
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "clinical_encounters",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    legacy_professional_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    present_illness = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    vitals = table.Column<string>(type: "jsonb", nullable: false),
                    asa = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    risk_assessment = table.Column<string>(type: "jsonb", nullable: false),
                    extraoral_exam = table.Column<string>(type: "jsonb", nullable: false),
                    intraoral_exam = table.Column<string>(type: "jsonb", nullable: false),
                    pain = table.Column<string>(type: "jsonb", nullable: false),
                    caries_risk = table.Column<string>(type: "jsonb", nullable: false),
                    periodontal_risk = table.Column<string>(type: "jsonb", nullable: false),
                    diagnoses = table.Column<string>(type: "jsonb", nullable: false),
                    diagnosis_summary = table.Column<string>(type: "text", nullable: false),
                    prognosis = table.Column<string>(type: "jsonb", nullable: false),
                    periodontal_diagnosis = table.Column<string>(type: "jsonb", nullable: false),
                    maintenance_interval = table.Column<string>(type: "jsonb", nullable: false),
                    procedures = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    materials = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    requested_exams = table.Column<string>(type: "jsonb", nullable: false),
                    exam_findings = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    evolution = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    next_visit = table.Column<DateOnly>(type: "date", nullable: true),
                    performed_treatments = table.Column<string>(type: "jsonb", nullable: false),
                    chart_snapshot = table.Column<string>(type: "jsonb", nullable: true),
                    clinical_snapshot = table.Column<string>(type: "jsonb", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clinical_encounters", x => x.id);
                    table.CheckConstraint("ck_clinical_encounters_asa", "asa IN ('', 'I', 'II', 'III', 'IV')");
                    table.ForeignKey(
                        name: "fk_clinical_encounters_appointments_appointment_id",
                        column: x => x.appointment_id,
                        principalTable: "appointments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_clinical_encounters_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_clinical_encounters_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_clinical_encounters_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_clinical_encounters_professionals_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professionals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_clinical_encounters_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "outbound_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    appointment_start = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    type = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    channel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    recipient = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: true),
                    subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    parameters = table.Column<string>(type: "jsonb", nullable: true),
                    provider_template_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    provider_template_language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    delivered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    read_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    fallback_of_id = table.Column<Guid>(type: "uuid", nullable: true),
                    contingency_rule_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.CheckConstraint("ck_outbound_messages_status", "status IN ('pendiente', 'enviada', 'entregada', 'leida', 'fallida', 'descartada')");
                    table.CheckConstraint("ck_outbound_messages_type", "type IN ('confirmacion_cita', 'recordatorio_cita', 'reprogramacion_cita', 'cancelacion_cita', 'recuperacion_contrasena', 'invitacion')");
                    table.ForeignKey(
                        name: "fk_outbound_messages_appointments_appointment_id",
                        column: x => x.appointment_id,
                        principalTable: "appointments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_outbound_messages_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_outbound_messages_message_channels_channel",
                        column: x => x.channel,
                        principalTable: "message_channels",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_outbound_messages_message_contingency_rules_contingency_rul",
                        column: x => x.contingency_rule_id,
                        principalTable: "message_contingency_rules",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_outbound_messages_message_templates_template_id",
                        column: x => x.template_id,
                        principalTable: "message_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_outbound_messages_outbound_messages_fallback_of_id",
                        column: x => x.fallback_of_id,
                        principalTable: "outbound_messages",
                        principalColumn: "id",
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

            migrationBuilder.CreateTable(
                name: "sterilization_cycle_items",
                columns: table => new
                {
                    cycle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sterilization_cycle_items", x => new { x.cycle_id, x.item_id });
                    table.ForeignKey(
                        name: "fk_sterilization_cycle_items_inventory_items_item_id",
                        column: x => x.item_id,
                        principalTable: "inventory_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sterilization_cycle_items_sterilization_cycles_cycle_id",
                        column: x => x.cycle_id,
                        principalTable: "sterilization_cycles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    lot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    treatment_assignment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_movements", x => x.id);
                    table.CheckConstraint("ck_stock_movements_quantity", "quantity > 0");
                    table.CheckConstraint("ck_stock_movements_type", "type IN ('entrada', 'salida')");
                    table.ForeignKey(
                        name: "fk_stock_movements_institution_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "institution_branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_movements_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_movements_inventory_items_item_id",
                        column: x => x.item_id,
                        principalTable: "inventory_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_movements_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_movements_purchase_orders_purchase_order_id",
                        column: x => x.purchase_order_id,
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_movements_stock_lots_lot_id",
                        column: x => x.lot_id,
                        principalTable: "stock_lots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_movements_treatment_assignments_treatment_assignment_",
                        column: x => x.treatment_assignment_id,
                        principalTable: "treatment_assignments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_movements_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "clinical_attachments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    alias = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    mime = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    size = table.Column<long>(type: "bigint", nullable: false),
                    storage_path = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    linked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    removed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    purged_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    uploaded_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    metadata_version = table.Column<int>(type: "integer", nullable: false),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    clinical_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    study_date = table.Column<DateOnly>(type: "date", nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: true),
                    encounter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    treatment_assignment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    exam_request_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    zone = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    notes = table.Column<string>(type: "character varying(3000)", maxLength: 3000, nullable: false),
                    metadata_updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    archived_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clinical_attachments", x => x.id);
                    table.CheckConstraint("ck_clinical_attachments_kind", "kind IN ('radiografia_periapical', 'bitewing', 'panoramica', 'cbct', 'fotografias', 'modelos', 'pruebas_pulpares', 'laboratorio', 'interconsulta', 'biopsia', 'consentimiento', 'otro')");
                    table.CheckConstraint("ck_clinical_attachments_mime", "mime IN ('image/jpeg', 'image/png', 'image/webp', 'application/pdf')");
                    table.CheckConstraint("ck_clinical_attachments_size", "size BETWEEN 1 AND 20971520");
                    table.ForeignKey(
                        name: "fk_clinical_attachments_archive_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "archive_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_clinical_attachments_clinical_encounters_encounter_id",
                        column: x => x.encounter_id,
                        principalTable: "clinical_encounters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_clinical_attachments_institutions_institution_id",
                        column: x => x.institution_id,
                        principalTable: "institutions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_clinical_attachments_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_clinical_attachments_professionals_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professionals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_clinical_attachments_treatment_assignments_treatment_assign",
                        column: x => x.treatment_assignment_id,
                        principalTable: "treatment_assignments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_clinical_attachments_users_uploaded_by_user_id",
                        column: x => x.uploaded_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "encounter_notes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    encounter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    author_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_encounter_notes", x => x.id);
                    table.ForeignKey(
                        name: "fk_encounter_notes_clinical_encounters_encounter_id",
                        column: x => x.encounter_id,
                        principalTable: "clinical_encounters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_encounter_notes_users_author_user_id",
                        column: x => x.author_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "clinical_attachment_audit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    attachment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fields = table.Column<List<string>>(type: "text[]", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clinical_attachment_audit", x => x.id);
                    table.CheckConstraint("ck_clinical_attachment_audit_action", "action IN ('adjuntar', 'editar', 'archivar', 'restaurar')");
                    table.ForeignKey(
                        name: "fk_clinical_attachment_audit_clinical_attachments_attachment_id",
                        column: x => x.attachment_id,
                        principalTable: "clinical_attachments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_clinical_attachment_audit_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "clinical_attachment_tags",
                columns: table => new
                {
                    attachment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clinical_attachment_tags", x => new { x.attachment_id, x.tag_id });
                    table.ForeignKey(
                        name: "fk_clinical_attachment_tags_archive_tags_tag_id",
                        column: x => x.tag_id,
                        principalTable: "archive_tags",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_clinical_attachment_tags_clinical_attachments_attachment_id",
                        column: x => x.attachment_id,
                        principalTable: "clinical_attachments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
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

            migrationBuilder.InsertData(
                table: "message_variables",
                columns: new[] { "token", "example", "fallback", "label", "scope", "sort_order", "source" },
                values: new object[,]
                {
                    { "[consultorio]", "Consultorio 1", "por confirmar", "Consultorio", "cita", 7, "Consultorio de la cita" },
                    { "[dirección de la sede]", "Av. Amazonas N24-03", "", "Dirección de la sede", "cita", 15, "Dirección de la sede de la cita" },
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
                    { "[sede]", "Sede Norte", "", "Sede", "cita", 14, "Nombre de la sede de la cita" },
                    { "[tratamiento]", "Limpieza dental", "por confirmar", "Tratamiento", "cita", 8, "Tratamiento de la cita" },
                    { "[vigencia]", "60 minutos", null, "Vigencia", "personal", 13, "Cuánto vale el enlace" }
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

            migrationBuilder.CreateIndex(
                name: "ix_access_requests_created_at",
                table: "access_requests",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_access_requests_linked_user_id",
                table: "access_requests",
                column: "linked_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_access_requests_open_email",
                table: "access_requests",
                columns: new[] { "institution_id", "email" },
                unique: true,
                filter: "status <> 'created'");

            migrationBuilder.CreateIndex(
                name: "ix_access_requests_reviewed_by_user_id",
                table: "access_requests",
                column: "reviewed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_access_requests_suggested_professional_id",
                table: "access_requests",
                column: "suggested_professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_access_requests_suggested_user_id",
                table: "access_requests",
                column: "suggested_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_access_requests_updated_at",
                table: "access_requests",
                column: "updated_at");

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
                name: "ix_appointments_branch_id_start",
                table: "appointments",
                columns: new[] { "branch_id", "start" });

            migrationBuilder.CreateIndex(
                name: "ix_appointments_created_by_user_id",
                table: "appointments",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_appointments_institution_id",
                table: "appointments",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_appointments_patient_id_start",
                table: "appointments",
                columns: new[] { "patient_id", "start" });

            migrationBuilder.CreateIndex(
                name: "ix_appointments_professional_id_start",
                table: "appointments",
                columns: new[] { "professional_id", "start" });

            migrationBuilder.CreateIndex(
                name: "ix_appointments_room_id_start",
                table: "appointments",
                columns: new[] { "room_id", "start" });

            migrationBuilder.CreateIndex(
                name: "ix_appointments_start",
                table: "appointments",
                column: "start");

            migrationBuilder.CreateIndex(
                name: "ix_appointments_status_changed_by_user_id",
                table: "appointments",
                column: "status_changed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_appointments_treatment_id",
                table: "appointments",
                column: "treatment_id");

            migrationBuilder.CreateIndex(
                name: "ix_archive_categories_institution_id",
                table: "archive_categories",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_archive_tags_institution_id",
                table: "archive_tags",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachment_audit_actor_user_id",
                table: "clinical_attachment_audit",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachment_audit_attachment_id_at",
                table: "clinical_attachment_audit",
                columns: new[] { "attachment_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachment_tags_tag_id",
                table: "clinical_attachment_tags",
                column: "tag_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachments_category_id",
                table: "clinical_attachments",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachments_encounter_id",
                table: "clinical_attachments",
                column: "encounter_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachments_institution_id",
                table: "clinical_attachments",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachments_linked_at_created_at",
                table: "clinical_attachments",
                columns: new[] { "linked_at", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachments_patient_id",
                table: "clinical_attachments",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachments_patient_id_digest",
                table: "clinical_attachments",
                columns: new[] { "patient_id", "digest" });

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachments_professional_id",
                table: "clinical_attachments",
                column: "professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachments_treatment_assignment_id",
                table: "clinical_attachments",
                column: "treatment_assignment_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_attachments_uploaded_by_user_id",
                table: "clinical_attachments",
                column: "uploaded_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_encounters_appointment_id",
                table: "clinical_encounters",
                column: "appointment_id",
                unique: true,
                filter: "appointment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_encounters_branch_id",
                table: "clinical_encounters",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_encounters_created_by_user_id",
                table: "clinical_encounters",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_encounters_date",
                table: "clinical_encounters",
                column: "date");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_encounters_institution_id",
                table: "clinical_encounters",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_encounters_patient_id_date",
                table: "clinical_encounters",
                columns: new[] { "patient_id", "date" });

            migrationBuilder.CreateIndex(
                name: "ix_clinical_encounters_professional_id",
                table: "clinical_encounters",
                column: "professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_record_versions_patient_id_revision",
                table: "clinical_record_versions",
                columns: new[] { "patient_id", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_clinical_record_versions_saved_by_user_id",
                table: "clinical_record_versions",
                column: "saved_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_records_institution_id",
                table: "clinical_records",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_records_updated_by_user_id",
                table: "clinical_records",
                column: "updated_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_encounter_notes_author_user_id",
                table: "encounter_notes",
                column: "author_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_encounter_notes_encounter_id",
                table: "encounter_notes",
                column: "encounter_id");

            migrationBuilder.CreateIndex(
                name: "ix_financial_payments_branch_id",
                table: "financial_payments",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_financial_payments_date",
                table: "financial_payments",
                column: "date");

            migrationBuilder.CreateIndex(
                name: "ix_financial_payments_institution_id",
                table: "financial_payments",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_financial_payments_patient_id_treatment_id",
                table: "financial_payments",
                columns: new[] { "patient_id", "treatment_id" });

            migrationBuilder.CreateIndex(
                name: "ix_financial_payments_registered_by_user_id",
                table: "financial_payments",
                column: "registered_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_financial_payments_treatment_id",
                table: "financial_payments",
                column: "treatment_id");

            migrationBuilder.CreateIndex(
                name: "ix_financial_payments_voided_by_user_id",
                table: "financial_payments",
                column: "voided_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_institution_branches_main",
                table: "institution_branches",
                column: "institution_id",
                unique: true,
                filter: "is_main");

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

            migrationBuilder.CreateIndex(
                name: "ix_institutions_slug",
                table: "institutions",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_institutions_updated_by_user_id",
                table: "institutions",
                column: "updated_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_inventory_items_institution_id",
                table: "inventory_items",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_inventory_items_name",
                table: "inventory_items",
                column: "name");

            migrationBuilder.CreateIndex(
                name: "ix_inventory_stock_branch_id",
                table: "inventory_stock",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_inventory_stock_institution_id",
                table: "inventory_stock",
                column: "institution_id");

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

            migrationBuilder.CreateIndex(
                name: "ix_message_template_variables_variable_token",
                table: "message_template_variables",
                column: "variable_token");

            migrationBuilder.CreateIndex(
                name: "ix_message_templates_channel",
                table: "message_templates",
                column: "channel");

            migrationBuilder.CreateIndex(
                name: "ix_message_templates_institution_id_type_channel",
                table: "message_templates",
                columns: new[] { "institution_id", "type", "channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_message_templates_updated_by_user_id",
                table: "message_templates",
                column: "updated_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_appointment_id_type_appointment_start",
                table: "outbound_messages",
                columns: new[] { "appointment_id", "type", "appointment_start" },
                unique: true,
                filter: "appointment_id IS NOT NULL AND status <> 'descartada' AND fallback_of_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_channel",
                table: "outbound_messages",
                column: "channel");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_contingency_rule_id",
                table: "outbound_messages",
                column: "contingency_rule_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_fallback_of_id",
                table: "outbound_messages",
                column: "fallback_of_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_institution_id",
                table: "outbound_messages",
                column: "institution_id");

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
                name: "ix_outbound_messages_template_id",
                table: "outbound_messages",
                column: "template_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_messages_user_id",
                table: "outbound_messages",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_password_reset_tokens_token_hash",
                table: "password_reset_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_password_reset_tokens_user_id",
                table: "password_reset_tokens",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_patients_created_at",
                table: "patients",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_patients_created_by_user_id",
                table: "patients",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_patients_deleted_at",
                table: "patients",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "ix_patients_deleted_by_user_id",
                table: "patients",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_patients_document_id",
                table: "patients",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "ix_patients_institution_id_record_number",
                table: "patients",
                columns: new[] { "institution_id", "record_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_patients_updated_by_user_id",
                table: "patients",
                column: "updated_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_professional_absences_created_by_user_id",
                table: "professional_absences",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_professional_absences_institution_id",
                table: "professional_absences",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_professional_absences_professional_id_start_date",
                table: "professional_absences",
                columns: new[] { "professional_id", "start_date" });

            migrationBuilder.CreateIndex(
                name: "ix_professional_specialties_specialty_id",
                table: "professional_specialties",
                column: "specialty_id");

            migrationBuilder.CreateIndex(
                name: "ix_professional_types_institution_id_normalized_name",
                table: "professional_types",
                columns: new[] { "institution_id", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_professionals_institution_id",
                table: "professionals",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_professionals_name",
                table: "professionals",
                column: "name");

            migrationBuilder.CreateIndex(
                name: "ix_professionals_professional_type_id",
                table: "professionals",
                column: "professional_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_order_lines_item_id",
                table: "purchase_order_lines",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_order_lines_purchase_order_id",
                table: "purchase_order_lines",
                column: "purchase_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_branch_id",
                table: "purchase_orders",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_created_at",
                table: "purchase_orders",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_created_by_user_id",
                table: "purchase_orders",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_institution_id",
                table: "purchase_orders",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_supplier_id",
                table: "purchase_orders",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_institution_id",
                table: "refresh_tokens",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_token_hash",
                table: "refresh_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_user_id",
                table: "refresh_tokens",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_rooms_institution_id",
                table: "rooms",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_rooms_name_active",
                table: "rooms",
                columns: new[] { "branch_id", "name" },
                unique: true,
                filter: "active");

            migrationBuilder.CreateIndex(
                name: "ix_schedule_blocks_branch_id",
                table: "schedule_blocks",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_schedule_blocks_created_by_user_id",
                table: "schedule_blocks",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_schedule_blocks_institution_id",
                table: "schedule_blocks",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_schedule_blocks_professional_id",
                table: "schedule_blocks",
                column: "professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_schedule_blocks_room_id",
                table: "schedule_blocks",
                column: "room_id");

            migrationBuilder.CreateIndex(
                name: "ix_schedule_blocks_start",
                table: "schedule_blocks",
                column: "start");

            migrationBuilder.CreateIndex(
                name: "ix_specialties_institution_id_normalized_name",
                table: "specialties",
                columns: new[] { "institution_id", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_specialty_professional_types_professional_type_id",
                table: "specialty_professional_types",
                column: "professional_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_staff_branch_assignments_branch_id",
                table: "staff_branch_assignments",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_access_roles_access_role_id",
                table: "staff_member_access_roles",
                column: "access_role_id");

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
                name: "ix_staff_members_professional_id",
                table: "staff_members",
                column: "professional_id",
                unique: true,
                filter: "professional_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_user_id",
                table: "staff_members",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_sterilization_cycle_items_item_id",
                table: "sterilization_cycle_items",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_sterilization_cycles_branch_id",
                table: "sterilization_cycles",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_sterilization_cycles_created_by_user_id",
                table: "sterilization_cycles",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_sterilization_cycles_institution_id",
                table: "sterilization_cycles",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_sterilization_cycles_performed_at",
                table: "sterilization_cycles",
                column: "performed_at");

            migrationBuilder.CreateIndex(
                name: "ix_sterilization_cycles_responsible_professional_id",
                table: "sterilization_cycles",
                column: "responsible_professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_lots_branch_id",
                table: "stock_lots",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_lots_institution_id",
                table: "stock_lots",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_lots_item_id_branch_id_expiration_date",
                table: "stock_lots",
                columns: new[] { "item_id", "branch_id", "expiration_date" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_lots_purchase_order_id",
                table: "stock_lots",
                column: "purchase_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_branch_id",
                table: "stock_movements",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_created_by_user_id",
                table: "stock_movements",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_institution_id",
                table: "stock_movements",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_item_id_branch_id_created_at",
                table: "stock_movements",
                columns: new[] { "item_id", "branch_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_lot_id",
                table: "stock_movements",
                column: "lot_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_patient_id",
                table: "stock_movements",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_purchase_order_id",
                table: "stock_movements",
                column: "purchase_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_treatment_assignment_id",
                table: "stock_movements",
                column: "treatment_assignment_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_type_created_at",
                table: "stock_movements",
                columns: new[] { "type", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_institution_id",
                table: "suppliers",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_treatment_assignments_branch_id",
                table: "treatment_assignments",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_treatment_assignments_created_by_user_id",
                table: "treatment_assignments",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_treatment_assignments_institution_id",
                table: "treatment_assignments",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_treatment_assignments_patient_id_start_date",
                table: "treatment_assignments",
                columns: new[] { "patient_id", "start_date" });

            migrationBuilder.CreateIndex(
                name: "ix_treatment_assignments_professional_id_start_date",
                table: "treatment_assignments",
                columns: new[] { "professional_id", "start_date" });

            migrationBuilder.CreateIndex(
                name: "ix_treatment_assignments_source_key",
                table: "treatment_assignments",
                column: "source_key",
                unique: true,
                filter: "source_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_treatment_assignments_treatment_id_start_date",
                table: "treatment_assignments",
                columns: new[] { "treatment_id", "start_date" });

            migrationBuilder.CreateIndex(
                name: "ix_treatment_consumptions_item_id",
                table: "treatment_consumptions",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_treatments_institution_id",
                table: "treatments",
                column: "institution_id");

            migrationBuilder.CreateIndex(
                name: "ix_users_email",
                table: "users",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_username",
                table: "users",
                column: "username",
                unique: true,
                filter: "username IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "access_requests");

            migrationBuilder.DropTable(
                name: "clinical_attachment_audit");

            migrationBuilder.DropTable(
                name: "clinical_attachment_tags");

            migrationBuilder.DropTable(
                name: "clinical_record_versions");

            migrationBuilder.DropTable(
                name: "encounter_notes");

            migrationBuilder.DropTable(
                name: "financial_payments");

            migrationBuilder.DropTable(
                name: "institution_email_settings");

            migrationBuilder.DropTable(
                name: "institution_whatsapp_settings");

            migrationBuilder.DropTable(
                name: "inventory_stock");

            migrationBuilder.DropTable(
                name: "message_template_variables");

            migrationBuilder.DropTable(
                name: "outbound_messages");

            migrationBuilder.DropTable(
                name: "password_reset_tokens");

            migrationBuilder.DropTable(
                name: "professional_absences");

            migrationBuilder.DropTable(
                name: "professional_specialties");

            migrationBuilder.DropTable(
                name: "purchase_order_lines");

            migrationBuilder.DropTable(
                name: "refresh_tokens");

            migrationBuilder.DropTable(
                name: "schedule_blocks");

            migrationBuilder.DropTable(
                name: "specialty_professional_types");

            migrationBuilder.DropTable(
                name: "staff_branch_assignments");

            migrationBuilder.DropTable(
                name: "staff_member_access_roles");

            migrationBuilder.DropTable(
                name: "sterilization_cycle_items");

            migrationBuilder.DropTable(
                name: "stock_movements");

            migrationBuilder.DropTable(
                name: "treatment_consumptions");

            migrationBuilder.DropTable(
                name: "archive_tags");

            migrationBuilder.DropTable(
                name: "clinical_attachments");

            migrationBuilder.DropTable(
                name: "clinical_records");

            migrationBuilder.DropTable(
                name: "message_variables");

            migrationBuilder.DropTable(
                name: "message_contingency_rules");

            migrationBuilder.DropTable(
                name: "message_templates");

            migrationBuilder.DropTable(
                name: "specialties");

            migrationBuilder.DropTable(
                name: "access_roles");

            migrationBuilder.DropTable(
                name: "staff_members");

            migrationBuilder.DropTable(
                name: "sterilization_cycles");

            migrationBuilder.DropTable(
                name: "stock_lots");

            migrationBuilder.DropTable(
                name: "archive_categories");

            migrationBuilder.DropTable(
                name: "clinical_encounters");

            migrationBuilder.DropTable(
                name: "treatment_assignments");

            migrationBuilder.DropTable(
                name: "message_channels");

            migrationBuilder.DropTable(
                name: "inventory_items");

            migrationBuilder.DropTable(
                name: "purchase_orders");

            migrationBuilder.DropTable(
                name: "appointments");

            migrationBuilder.DropTable(
                name: "suppliers");

            migrationBuilder.DropTable(
                name: "patients");

            migrationBuilder.DropTable(
                name: "professionals");

            migrationBuilder.DropTable(
                name: "rooms");

            migrationBuilder.DropTable(
                name: "treatments");

            migrationBuilder.DropTable(
                name: "professional_types");

            migrationBuilder.DropTable(
                name: "institution_branches");

            migrationBuilder.DropTable(
                name: "institutions");

            migrationBuilder.DropTable(
                name: "users");
        }
    }
}
