using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ShiftRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "shift_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: true),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: true),
                    weekdays_code = table.Column<string>(type: "character(7)", fixedLength: true, maxLength: 7, nullable: true),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shift_rules", x => x.id);
                    table.CheckConstraint("ck_shift_rules_weekdays", "weekdays_code IS NULL OR weekdays_code ~ '^[01]{7}$'");
                    table.ForeignKey(
                        name: "fk_shift_rules_attendance_policies_policy_id",
                        column: x => x.policy_id,
                        principalTable: "attendance_policies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_shift_rules_employees_employee_id",
                        column: x => x.employee_id,
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_shift_rules_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_shift_rules_employee_id_start_date",
                table: "shift_rules",
                columns: new[] { "employee_id", "start_date" });

            migrationBuilder.CreateIndex(
                name: "ix_shift_rules_policy_id",
                table: "shift_rules",
                column: "policy_id");

            migrationBuilder.CreateIndex(
                name: "ix_shift_rules_tenant_id",
                table: "shift_rules",
                column: "tenant_id");

            // Aislamiento por empresa también en la base (Row-Level Security), igual que el resto de las tablas de negocio.
            const string predicate =
                "current_setting('app.bypass_rls', true) = 'on' OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid";
            migrationBuilder.Sql("ALTER TABLE shift_rules ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("ALTER TABLE shift_rules FORCE ROW LEVEL SECURITY;");
            migrationBuilder.Sql($"CREATE POLICY tenant_isolation ON shift_rules USING ({predicate}) WITH CHECK ({predicate});");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "shift_rules");
        }
    }
}
