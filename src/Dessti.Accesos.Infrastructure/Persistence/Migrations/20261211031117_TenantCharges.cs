using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantCharges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenant_charges",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    concept = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    charged_on = table.Column<DateOnly>(type: "date", nullable: false),
                    recorded_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recorded_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    voided_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    voided_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    void_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenant_charges", x => x.id);
                    table.CheckConstraint("ck_tenant_charges_amount", "amount > 0");
                    table.ForeignKey(
                        name: "fk_tenant_charges_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tenant_charges_tenant_id_charged_on",
                table: "tenant_charges",
                columns: new[] { "tenant_id", "charged_on" });

            // Registro contable, igual que los pagos: no se borra ni se reescribe; solo se anula (sin revertir).
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION protect_tenant_charge() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'Los cargos no se borran: se anulan con un motivo.';
                    END IF;
                    IF NEW.tenant_id <> OLD.tenant_id OR NEW.amount <> OLD.amount OR NEW.charged_on <> OLD.charged_on
                       OR NEW.concept <> OLD.concept OR NEW.recorded_at_utc <> OLD.recorded_at_utc
                       OR (OLD.voided_at_utc IS NOT NULL AND NEW.voided_at_utc IS DISTINCT FROM OLD.voided_at_utc) THEN
                        RAISE EXCEPTION 'Un cargo registrado no se modifica: anúlalo y registra uno nuevo.';
                    END IF;
                    RETURN NEW;
                END $$;

                DROP TRIGGER IF EXISTS tenant_charges_protect ON tenant_charges;
                CREATE TRIGGER tenant_charges_protect
                    BEFORE UPDATE OR DELETE ON tenant_charges
                    FOR EACH ROW EXECUTE FUNCTION protect_tenant_charge();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS tenant_charges_protect ON tenant_charges;
                DROP FUNCTION IF EXISTS protect_tenant_charge();
                """);

            migrationBuilder.DropTable(
                name: "tenant_charges");
        }
    }
}
