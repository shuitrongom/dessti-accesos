using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ComplianceSuite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "max_gps_accuracy_meters",
                table: "tenants",
                type: "integer",
                nullable: false,
                defaultValue: 150);

            migrationBuilder.AddColumn<bool>(
                name: "require_approved_devices",
                table: "tenants",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "send_check_in_reminders",
                table: "tenants",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "send_weekly_summary",
                table: "tenants",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "birth_date",
                table: "employees",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "approval",
                table: "employee_devices",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Approved");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "approval_changed_at_utc",
                table: "employee_devices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "justification",
                table: "attendance_days",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "accuracy_meters",
                table: "access_events",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "incidence_id",
                table: "access_events",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "kiosk_id",
                table: "access_events",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "signature",
                table: "access_events",
                type: "character(64)",
                fixedLength: true,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "accuracy_meters",
                table: "access_attempts",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "incidences",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    from_date = table.Column<DateOnly>(type: "date", nullable: false),
                    to_date = table.Column<DateOnly>(type: "date", nullable: false),
                    punch_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    punch_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    minutes = table.Column<int>(type: "integer", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reviewed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_by_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    reviewed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    review_comment = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_access_event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incidences", x => x.id);
                    table.CheckConstraint("ck_incidences_range", "to_date >= from_date");
                    table.ForeignKey(
                        name: "fk_incidences_employees_employee_id",
                        column: x => x.employee_id,
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_incidences_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "integrity_seals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    event_count = table.Column<int>(type: "integer", nullable: false),
                    digest = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    previous_digest = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    sealed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_integrity_seals", x => x.id);
                    table.ForeignKey(
                        name: "fk_integrity_seals_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "kiosks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    work_site_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code_secret = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    device_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kiosks", x => x.id);
                    table.ForeignKey(
                        name: "fk_kiosks_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_kiosks_work_sites_work_site_id",
                        column: x => x.work_site_id,
                        principalTable: "work_sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reminder_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    sent_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reminder_logs", x => x.id);
                    table.ForeignKey(
                        name: "fk_reminder_logs_employees_employee_id",
                        column: x => x.employee_id,
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reminder_logs_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "shift_assignments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: true),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shift_assignments", x => x.id);
                    table.ForeignKey(
                        name: "fk_shift_assignments_attendance_policies_policy_id",
                        column: x => x.policy_id,
                        principalTable: "attendance_policies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_shift_assignments_employees_employee_id",
                        column: x => x.employee_id,
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_shift_assignments_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_access_events_incidence_id",
                table: "access_events",
                column: "incidence_id");

            migrationBuilder.CreateIndex(
                name: "ix_access_events_kiosk_id_occurred_at_utc",
                table: "access_events",
                columns: new[] { "kiosk_id", "occurred_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_incidences_employee_id_from_date_to_date",
                table: "incidences",
                columns: new[] { "employee_id", "from_date", "to_date" });

            migrationBuilder.CreateIndex(
                name: "ix_incidences_tenant_id_status_requested_at_utc",
                table: "incidences",
                columns: new[] { "tenant_id", "status", "requested_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_integrity_seals_tenant_id_date",
                table: "integrity_seals",
                columns: new[] { "tenant_id", "date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kiosks_tenant_id_name",
                table: "kiosks",
                columns: new[] { "tenant_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kiosks_work_site_id",
                table: "kiosks",
                column: "work_site_id");

            migrationBuilder.CreateIndex(
                name: "ix_reminder_logs_employee_id",
                table: "reminder_logs",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_reminder_logs_tenant_id_employee_id_date_kind",
                table: "reminder_logs",
                columns: new[] { "tenant_id", "employee_id", "date", "kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_shift_assignments_employee_id_date",
                table: "shift_assignments",
                columns: new[] { "employee_id", "date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_shift_assignments_policy_id",
                table: "shift_assignments",
                column: "policy_id");

            migrationBuilder.CreateIndex(
                name: "ix_shift_assignments_tenant_id_date",
                table: "shift_assignments",
                columns: new[] { "tenant_id", "date" });

            // Aislamiento por empresa (Row-Level Security) para las tablas nuevas, igual que el resto.
            const string predicate =
                "current_setting('app.bypass_rls', true) = 'on' OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid";
            foreach (var table in new[] { "incidences", "shift_assignments", "kiosks", "integrity_seals", "reminder_logs" })
            {
                migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"ALTER TABLE {table} FORCE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"CREATE POLICY tenant_isolation ON {table} USING ({predicate}) WITH CHECK ({predicate});");
            }

            // Registros inmutables también en la base: ni la aplicación ni una consulta manual pueden modificarlos o
            // borrarlos. Las correcciones se hacen con incidencias (registros nuevos). Junto con la firma HMAC y los sellos
            // diarios, alterar la evidencia exige desactivar el trigger, y aun así la verificación lo detecta.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION prevent_evidence_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Los registros de % son inmutables: no se pueden modificar ni borrar.', TG_TABLE_NAME
                        USING ERRCODE = 'integrity_constraint_violation';
                END;
                $$;
                """);
            migrationBuilder.Sql("CREATE TRIGGER access_events_immutable BEFORE UPDATE OR DELETE ON access_events FOR EACH ROW EXECUTE FUNCTION prevent_evidence_change();");
            migrationBuilder.Sql("CREATE TRIGGER integrity_seals_immutable BEFORE UPDATE OR DELETE ON integrity_seals FOR EACH ROW EXECUTE FUNCTION prevent_evidence_change();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS access_events_immutable ON access_events;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS integrity_seals_immutable ON integrity_seals;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS prevent_evidence_change();");

            migrationBuilder.DropTable(
                name: "incidences");

            migrationBuilder.DropTable(
                name: "integrity_seals");

            migrationBuilder.DropTable(
                name: "kiosks");

            migrationBuilder.DropTable(
                name: "reminder_logs");

            migrationBuilder.DropTable(
                name: "shift_assignments");

            migrationBuilder.DropIndex(
                name: "ix_access_events_incidence_id",
                table: "access_events");

            migrationBuilder.DropIndex(
                name: "ix_access_events_kiosk_id_occurred_at_utc",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "max_gps_accuracy_meters",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "require_approved_devices",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "send_check_in_reminders",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "send_weekly_summary",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "birth_date",
                table: "employees");

            migrationBuilder.DropColumn(
                name: "approval",
                table: "employee_devices");

            migrationBuilder.DropColumn(
                name: "approval_changed_at_utc",
                table: "employee_devices");

            migrationBuilder.DropColumn(
                name: "justification",
                table: "attendance_days");

            migrationBuilder.DropColumn(
                name: "accuracy_meters",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "incidence_id",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "kiosk_id",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "signature",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "accuracy_meters",
                table: "access_attempts");
        }
    }
}
