using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicApp.Api.Data.Migrations
{
    /// <summary>
    /// ADM-02: revisión de solicitudes de acceso. Estados del front (<c>pendiente</c> → <c>pending</c>), nombres
    /// separados, usuario propuesto, quién revisó, persona sugerida y cuenta vinculada. Una sola solicitud abierta
    /// por correo.
    /// </summary>
    public partial class SolicitudesAccesoRevision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "first_name",
                table: "access_requests",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "last_name",
                table: "access_requests",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "linked_user_id",
                table: "access_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "requested_username",
                table: "access_requests",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "reviewed_at",
                table: "access_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reviewed_by_user_id",
                table: "access_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "suggested_professional_id",
                table: "access_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "suggested_user_id",
                table: "access_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "access_requests",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            // Datos viejos: el estado al valor del front, la fecha de actualización y los nombres separados (primera
            // palabra como nombres y el resto como apellidos, igual que el front).
            migrationBuilder.Sql("""
                UPDATE access_requests SET status = 'pending' WHERE status = 'pendiente';
                UPDATE access_requests SET
                    updated_at = created_at,
                    first_name = left(split_part(btrim(full_name), ' ', 1), 80),
                    last_name = left(btrim(substr(btrim(full_name), length(split_part(btrim(full_name), ' ', 1)) + 1)), 80);
                """);

            // Antes, cada envío creaba una fila. Del mismo correo queda solo la más reciente (lo que hace ahora el
            // endpoint público: actualizar la solicitud abierta), para poder crear el índice único.
            migrationBuilder.Sql("""
                DELETE FROM access_requests older USING access_requests newer
                WHERE older.email = newer.email
                  AND older.status <> 'created' AND newer.status <> 'created'
                  AND (older.created_at, older.id) < (newer.created_at, newer.id);
                """);

            migrationBuilder.CreateIndex(
                name: "ix_access_requests_linked_user_id",
                table: "access_requests",
                column: "linked_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_access_requests_open_email",
                table: "access_requests",
                column: "email",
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

            migrationBuilder.AddCheckConstraint(
                name: "ck_access_requests_status",
                table: "access_requests",
                sql: "status IN ('pending', 'reviewed', 'approved', 'rejected', 'created')");

            migrationBuilder.AddForeignKey(
                name: "fk_access_requests_professionals_suggested_professional_id",
                table: "access_requests",
                column: "suggested_professional_id",
                principalTable: "professionals",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_access_requests_users_linked_user_id",
                table: "access_requests",
                column: "linked_user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_access_requests_users_reviewed_by_user_id",
                table: "access_requests",
                column: "reviewed_by_user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_access_requests_users_suggested_user_id",
                table: "access_requests",
                column: "suggested_user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_access_requests_professionals_suggested_professional_id",
                table: "access_requests");

            migrationBuilder.DropForeignKey(
                name: "fk_access_requests_users_linked_user_id",
                table: "access_requests");

            migrationBuilder.DropForeignKey(
                name: "fk_access_requests_users_reviewed_by_user_id",
                table: "access_requests");

            migrationBuilder.DropForeignKey(
                name: "fk_access_requests_users_suggested_user_id",
                table: "access_requests");

            migrationBuilder.DropIndex(
                name: "ix_access_requests_linked_user_id",
                table: "access_requests");

            migrationBuilder.DropIndex(
                name: "ix_access_requests_open_email",
                table: "access_requests");

            migrationBuilder.DropIndex(
                name: "ix_access_requests_reviewed_by_user_id",
                table: "access_requests");

            migrationBuilder.DropIndex(
                name: "ix_access_requests_suggested_professional_id",
                table: "access_requests");

            migrationBuilder.DropIndex(
                name: "ix_access_requests_suggested_user_id",
                table: "access_requests");

            migrationBuilder.DropIndex(
                name: "ix_access_requests_updated_at",
                table: "access_requests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_access_requests_status",
                table: "access_requests");

            migrationBuilder.Sql("UPDATE access_requests SET status = 'pendiente' WHERE status = 'pending';");

            migrationBuilder.DropColumn(
                name: "first_name",
                table: "access_requests");

            migrationBuilder.DropColumn(
                name: "last_name",
                table: "access_requests");

            migrationBuilder.DropColumn(
                name: "linked_user_id",
                table: "access_requests");

            migrationBuilder.DropColumn(
                name: "requested_username",
                table: "access_requests");

            migrationBuilder.DropColumn(
                name: "reviewed_at",
                table: "access_requests");

            migrationBuilder.DropColumn(
                name: "reviewed_by_user_id",
                table: "access_requests");

            migrationBuilder.DropColumn(
                name: "suggested_professional_id",
                table: "access_requests");

            migrationBuilder.DropColumn(
                name: "suggested_user_id",
                table: "access_requests");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "access_requests");
        }
    }
}
