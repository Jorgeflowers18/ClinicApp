using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicApp.Api.Data.Migrations
{
    /// <summary>
    /// ADM-01: nombre de usuario, estado de la cuenta (<c>active</c>, <c>inactive</c> o <c>blocked</c>) y fecha en que
    /// se eligió la contraseña. <c>active</c> pasa a ser una columna generada desde <c>status</c>.
    /// </summary>
    public partial class CuentasUsuarioEstado : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "password_set_at",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "users",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "active");

            migrationBuilder.AddColumn<string>(
                name: "username",
                table: "users",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            // El estado sale de active. Las cuentas que ya existen se consideran con contraseña elegida: no quedan
            // pendientes.
            migrationBuilder.Sql(
                "UPDATE users SET status = CASE WHEN active THEN 'active' ELSE 'inactive' END, password_set_at = created_at;");

            // PostgreSQL no convierte una columna existente en generada: se borra y se vuelve a crear.
            migrationBuilder.DropColumn(
                name: "active",
                table: "users");

            migrationBuilder.AddColumn<bool>(
                name: "active",
                table: "users",
                type: "boolean",
                nullable: false,
                computedColumnSql: "status = 'active'",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_username",
                table: "users",
                column: "username",
                unique: true,
                filter: "username IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_status",
                table: "users",
                sql: "status IN ('active', 'inactive', 'blocked')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_users_username",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_status",
                table: "users");

            migrationBuilder.DropColumn(
                name: "active",
                table: "users");

            migrationBuilder.AddColumn<bool>(
                name: "active",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            // Bloqueada vuelve como desactivada.
            migrationBuilder.Sql("UPDATE users SET active = (status = 'active');");

            migrationBuilder.DropColumn(
                name: "password_set_at",
                table: "users");

            migrationBuilder.DropColumn(
                name: "status",
                table: "users");

            migrationBuilder.DropColumn(
                name: "username",
                table: "users");
        }
    }
}
