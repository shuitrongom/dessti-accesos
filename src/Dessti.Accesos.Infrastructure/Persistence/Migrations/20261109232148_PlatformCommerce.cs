using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformCommerce : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "employee_limit",
                table: "tenants",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "announcements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    starts_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    archived_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_announcements", x => x.id);
                    table.ForeignKey(
                        name: "fk_announcements_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tenant_payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    paid_on = table.Column<DateOnly>(type: "date", nullable: false),
                    method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    notes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    recorded_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recorded_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    voided_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    voided_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    void_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenant_payments", x => x.id);
                    table.CheckConstraint("ck_tenant_payments_amount", "amount > 0");
                    table.ForeignKey(
                        name: "fk_tenant_payments_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_announcements_archived_at_utc_starts_at_utc",
                table: "announcements",
                columns: new[] { "archived_at_utc", "starts_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_announcements_tenant_id",
                table: "announcements",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_tenant_payments_tenant_id_paid_on",
                table: "tenant_payments",
                columns: new[] { "tenant_id", "paid_on" });

            // Registro contable: los pagos no se borran ni se reescriben; solo se anulan (y la anulación no se revierte).
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION protect_tenant_payment() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'Los pagos no se borran: se anulan con un motivo.';
                    END IF;
                    IF NEW.tenant_id <> OLD.tenant_id OR NEW.amount <> OLD.amount OR NEW.paid_on <> OLD.paid_on
                       OR NEW.method <> OLD.method OR NEW.recorded_at_utc <> OLD.recorded_at_utc
                       OR (OLD.voided_at_utc IS NOT NULL AND NEW.voided_at_utc IS DISTINCT FROM OLD.voided_at_utc) THEN
                        RAISE EXCEPTION 'Un pago registrado no se modifica: anúlalo y registra uno nuevo.';
                    END IF;
                    RETURN NEW;
                END $$;

                CREATE TRIGGER tenant_payments_protect
                    BEFORE UPDATE OR DELETE ON tenant_payments
                    FOR EACH ROW EXECUTE FUNCTION protect_tenant_payment();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS tenant_payments_protect ON tenant_payments;
                DROP FUNCTION IF EXISTS protect_tenant_payment();
                """);

            migrationBuilder.DropTable(
                name: "announcements");

            migrationBuilder.DropTable(
                name: "tenant_payments");

            migrationBuilder.DropColumn(
                name: "employee_limit",
                table: "tenants");
        }
    }
}
