using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ClinicApp.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SedesEnLosDatos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_stock_movements_item_id_created_at",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "ix_stock_lots_item_id_expiration_date",
                table: "stock_lots");

            migrationBuilder.DropIndex(
                name: "ix_rooms_name_active",
                table: "rooms");

            migrationBuilder.AddColumn<Guid>(
                name: "branch_id",
                table: "treatment_assignments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "branch_id",
                table: "stock_movements",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "branch_id",
                table: "stock_lots",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "branch_id",
                table: "sterilization_cycles",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "branch_id",
                table: "schedule_blocks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "branch_id",
                table: "rooms",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "branch_id",
                table: "purchase_orders",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "branch_id",
                table: "financial_payments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "branch_id",
                table: "clinical_encounters",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "branch_id",
                table: "appointments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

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

            migrationBuilder.InsertData(
                table: "message_variables",
                columns: new[] { "token", "example", "fallback", "label", "scope", "sort_order", "source" },
                values: new object[,]
                {
                    { "[dirección de la sede]", "Av. Amazonas N24-03", "", "Dirección de la sede", "cita", 15, "Dirección de la sede de la cita" },
                    { "[sede]", "Sede Norte", "", "Sede", "cita", 14, "Nombre de la sede de la cita" }
                });

            // MC-02: cada clínica tiene al menos una sede, y lo que ya existe pasa a su sede principal.
            migrationBuilder.Sql("""
                INSERT INTO institution_branches (id, institution_id, position, name, address, phone, hours, is_main, active)
                SELECT gen_random_uuid(), i.id, 0, 'Sede principal', '', '', '', true, true
                FROM institutions i WHERE NOT EXISTS (SELECT 1 FROM institution_branches b WHERE b.institution_id = i.id);
                """);
            migrationBuilder.Sql("""
                WITH main AS (
                    SELECT DISTINCT ON (institution_id) institution_id, id FROM institution_branches
                    ORDER BY institution_id, is_main DESC, active DESC, position)
                UPDATE rooms t SET branch_id = main.id FROM main WHERE t.institution_id = main.institution_id;
                WITH main AS (
                    SELECT DISTINCT ON (institution_id) institution_id, id FROM institution_branches
                    ORDER BY institution_id, is_main DESC, active DESC, position)
                UPDATE appointments t SET branch_id = main.id FROM main WHERE t.institution_id = main.institution_id;
                WITH main AS (
                    SELECT DISTINCT ON (institution_id) institution_id, id FROM institution_branches
                    ORDER BY institution_id, is_main DESC, active DESC, position)
                UPDATE clinical_encounters t SET branch_id = main.id FROM main WHERE t.institution_id = main.institution_id;
                WITH main AS (
                    SELECT DISTINCT ON (institution_id) institution_id, id FROM institution_branches
                    ORDER BY institution_id, is_main DESC, active DESC, position)
                UPDATE treatment_assignments t SET branch_id = main.id FROM main WHERE t.institution_id = main.institution_id;
                WITH main AS (
                    SELECT DISTINCT ON (institution_id) institution_id, id FROM institution_branches
                    ORDER BY institution_id, is_main DESC, active DESC, position)
                UPDATE stock_lots t SET branch_id = main.id FROM main WHERE t.institution_id = main.institution_id;
                WITH main AS (
                    SELECT DISTINCT ON (institution_id) institution_id, id FROM institution_branches
                    ORDER BY institution_id, is_main DESC, active DESC, position)
                UPDATE stock_movements t SET branch_id = main.id FROM main WHERE t.institution_id = main.institution_id;
                WITH main AS (
                    SELECT DISTINCT ON (institution_id) institution_id, id FROM institution_branches
                    ORDER BY institution_id, is_main DESC, active DESC, position)
                UPDATE purchase_orders t SET branch_id = main.id FROM main WHERE t.institution_id = main.institution_id;
                WITH main AS (
                    SELECT DISTINCT ON (institution_id) institution_id, id FROM institution_branches
                    ORDER BY institution_id, is_main DESC, active DESC, position)
                UPDATE sterilization_cycles t SET branch_id = main.id FROM main WHERE t.institution_id = main.institution_id;
                WITH main AS (
                    SELECT DISTINCT ON (institution_id) institution_id, id FROM institution_branches
                    ORDER BY institution_id, is_main DESC, active DESC, position)
                UPDATE financial_payments t SET branch_id = main.id FROM main WHERE t.institution_id = main.institution_id;
                UPDATE schedule_blocks b SET branch_id = r.branch_id FROM rooms r WHERE b.room_id = r.id;
                """);

            // El stock de cada insumo pasa a su sede principal; las demás sedes empiezan en 0. Todas con el mínimo de hoy.
            migrationBuilder.Sql("""
                WITH main AS (
                    SELECT DISTINCT ON (institution_id) institution_id, id FROM institution_branches
                    ORDER BY institution_id, is_main DESC, active DESC, position)
                INSERT INTO inventory_stock (item_id, branch_id, institution_id, stock, min_stock, updated_at)
                SELECT i.id, b.id, i.institution_id, CASE WHEN b.id = main.id THEN i.stock ELSE 0 END, i.min_stock, now()
                FROM inventory_items i
                JOIN institution_branches b ON b.institution_id = i.institution_id
                JOIN main ON main.institution_id = i.institution_id;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_treatment_assignments_branch_id",
                table: "treatment_assignments",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_branch_id",
                table: "stock_movements",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_item_id_branch_id_created_at",
                table: "stock_movements",
                columns: new[] { "item_id", "branch_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_lots_branch_id",
                table: "stock_lots",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_lots_item_id_branch_id_expiration_date",
                table: "stock_lots",
                columns: new[] { "item_id", "branch_id", "expiration_date" });

            migrationBuilder.CreateIndex(
                name: "ix_sterilization_cycles_branch_id",
                table: "sterilization_cycles",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_schedule_blocks_branch_id",
                table: "schedule_blocks",
                column: "branch_id");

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
                name: "ix_purchase_orders_branch_id",
                table: "purchase_orders",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_financial_payments_branch_id",
                table: "financial_payments",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_clinical_encounters_branch_id",
                table: "clinical_encounters",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_appointments_branch_id_start",
                table: "appointments",
                columns: new[] { "branch_id", "start" });

            migrationBuilder.CreateIndex(
                name: "ix_inventory_stock_branch_id",
                table: "inventory_stock",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "ix_inventory_stock_institution_id",
                table: "inventory_stock",
                column: "institution_id");

            migrationBuilder.AddForeignKey(
                name: "fk_appointments_institution_branches_branch_id",
                table: "appointments",
                column: "branch_id",
                principalTable: "institution_branches",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_clinical_encounters_institution_branches_branch_id",
                table: "clinical_encounters",
                column: "branch_id",
                principalTable: "institution_branches",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_financial_payments_institution_branches_branch_id",
                table: "financial_payments",
                column: "branch_id",
                principalTable: "institution_branches",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_purchase_orders_institution_branches_branch_id",
                table: "purchase_orders",
                column: "branch_id",
                principalTable: "institution_branches",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_rooms_institution_branches_branch_id",
                table: "rooms",
                column: "branch_id",
                principalTable: "institution_branches",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_schedule_blocks_institution_branches_branch_id",
                table: "schedule_blocks",
                column: "branch_id",
                principalTable: "institution_branches",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_sterilization_cycles_institution_branches_branch_id",
                table: "sterilization_cycles",
                column: "branch_id",
                principalTable: "institution_branches",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_stock_lots_institution_branches_branch_id",
                table: "stock_lots",
                column: "branch_id",
                principalTable: "institution_branches",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_stock_movements_institution_branches_branch_id",
                table: "stock_movements",
                column: "branch_id",
                principalTable: "institution_branches",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_treatment_assignments_institution_branches_branch_id",
                table: "treatment_assignments",
                column: "branch_id",
                principalTable: "institution_branches",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // La API siempre manda la sede: ninguna columna branch_id se queda con un valor por defecto.
            migrationBuilder.Sql("""
                DO $$
                DECLARE t text;
                BEGIN
                    FOR t IN SELECT table_name FROM information_schema.columns
                             WHERE table_schema = 'public' AND column_name = 'branch_id' AND column_default IS NOT NULL
                    LOOP
                        EXECUTE format('ALTER TABLE %I ALTER COLUMN branch_id DROP DEFAULT', t);
                    END LOOP;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT institution_id FROM stock_lots GROUP BY institution_id HAVING count(DISTINCT branch_id) > 1)
                       OR EXISTS (SELECT institution_id FROM appointments GROUP BY institution_id HAVING count(DISTINCT branch_id) > 1) THEN
                        RAISE EXCEPTION 'Hay datos en más de una sede de una clínica: SedesEnLosDatos no se puede revertir sin mezclarlos.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_appointments_institution_branches_branch_id",
                table: "appointments");

            migrationBuilder.DropForeignKey(
                name: "fk_clinical_encounters_institution_branches_branch_id",
                table: "clinical_encounters");

            migrationBuilder.DropForeignKey(
                name: "fk_financial_payments_institution_branches_branch_id",
                table: "financial_payments");

            migrationBuilder.DropForeignKey(
                name: "fk_purchase_orders_institution_branches_branch_id",
                table: "purchase_orders");

            migrationBuilder.DropForeignKey(
                name: "fk_rooms_institution_branches_branch_id",
                table: "rooms");

            migrationBuilder.DropForeignKey(
                name: "fk_schedule_blocks_institution_branches_branch_id",
                table: "schedule_blocks");

            migrationBuilder.DropForeignKey(
                name: "fk_sterilization_cycles_institution_branches_branch_id",
                table: "sterilization_cycles");

            migrationBuilder.DropForeignKey(
                name: "fk_stock_lots_institution_branches_branch_id",
                table: "stock_lots");

            migrationBuilder.DropForeignKey(
                name: "fk_stock_movements_institution_branches_branch_id",
                table: "stock_movements");

            migrationBuilder.DropForeignKey(
                name: "fk_treatment_assignments_institution_branches_branch_id",
                table: "treatment_assignments");

            migrationBuilder.DropTable(
                name: "inventory_stock");

            migrationBuilder.DropIndex(
                name: "ix_treatment_assignments_branch_id",
                table: "treatment_assignments");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_branch_id",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_item_id_branch_id_created_at",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "ix_stock_lots_branch_id",
                table: "stock_lots");

            migrationBuilder.DropIndex(
                name: "ix_stock_lots_item_id_branch_id_expiration_date",
                table: "stock_lots");

            migrationBuilder.DropIndex(
                name: "ix_sterilization_cycles_branch_id",
                table: "sterilization_cycles");

            migrationBuilder.DropIndex(
                name: "ix_schedule_blocks_branch_id",
                table: "schedule_blocks");

            migrationBuilder.DropIndex(
                name: "ix_rooms_institution_id",
                table: "rooms");

            migrationBuilder.DropIndex(
                name: "ix_rooms_name_active",
                table: "rooms");

            migrationBuilder.DropIndex(
                name: "ix_purchase_orders_branch_id",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "ix_financial_payments_branch_id",
                table: "financial_payments");

            migrationBuilder.DropIndex(
                name: "ix_clinical_encounters_branch_id",
                table: "clinical_encounters");

            migrationBuilder.DropIndex(
                name: "ix_appointments_branch_id_start",
                table: "appointments");

            migrationBuilder.DeleteData(
                table: "message_variables",
                keyColumn: "token",
                keyValue: "[dirección de la sede]");

            migrationBuilder.DeleteData(
                table: "message_variables",
                keyColumn: "token",
                keyValue: "[sede]");

            migrationBuilder.DropColumn(
                name: "branch_id",
                table: "treatment_assignments");

            migrationBuilder.DropColumn(
                name: "branch_id",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "branch_id",
                table: "stock_lots");

            migrationBuilder.DropColumn(
                name: "branch_id",
                table: "sterilization_cycles");

            migrationBuilder.DropColumn(
                name: "branch_id",
                table: "schedule_blocks");

            migrationBuilder.DropColumn(
                name: "branch_id",
                table: "rooms");

            migrationBuilder.DropColumn(
                name: "branch_id",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "branch_id",
                table: "financial_payments");

            migrationBuilder.DropColumn(
                name: "branch_id",
                table: "clinical_encounters");

            migrationBuilder.DropColumn(
                name: "branch_id",
                table: "appointments");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_item_id_created_at",
                table: "stock_movements",
                columns: new[] { "item_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_lots_item_id_expiration_date",
                table: "stock_lots",
                columns: new[] { "item_id", "expiration_date" });

            migrationBuilder.CreateIndex(
                name: "ix_rooms_name_active",
                table: "rooms",
                columns: new[] { "institution_id", "name" },
                unique: true,
                filter: "active");
        }
    }
}
