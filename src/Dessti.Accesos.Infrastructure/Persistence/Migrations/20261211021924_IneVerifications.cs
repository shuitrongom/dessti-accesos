using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IneVerifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ine_verifications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    full_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    curp = table.Column<string>(type: "character varying(18)", maxLength: 18, nullable: true),
                    elector_key = table.Column<string>(type: "character varying(18)", maxLength: 18, nullable: true),
                    cic = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    citizen_id = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    valid_until_year = table.Column<int>(type: "integer", nullable: true),
                    mrz_read = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    checks_json = table.Column<string>(type: "jsonb", nullable: false),
                    source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    front_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    back_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    captured_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reviewed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    review_note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ine_verifications", x => x.id);
                    table.ForeignKey(
                        name: "fk_ine_verifications_employees_employee_id",
                        column: x => x.employee_id,
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_ine_verifications_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ine_verifications_employee_id",
                table: "ine_verifications",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_ine_verifications_tenant_id_curp",
                table: "ine_verifications",
                columns: new[] { "tenant_id", "curp" });

            migrationBuilder.CreateIndex(
                name: "ix_ine_verifications_tenant_id_elector_key",
                table: "ine_verifications",
                columns: new[] { "tenant_id", "elector_key" });

            migrationBuilder.CreateIndex(
                name: "ix_ine_verifications_tenant_id_employee_id_captured_at_utc",
                table: "ine_verifications",
                columns: new[] { "tenant_id", "employee_id", "captured_at_utc" });

            const string predicate =
                "current_setting('app.bypass_rls', true) = 'on' OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid";
            migrationBuilder.Sql("ALTER TABLE ine_verifications ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("ALTER TABLE ine_verifications FORCE ROW LEVEL SECURITY;");
            migrationBuilder.Sql($"CREATE POLICY tenant_isolation ON ine_verifications USING ({predicate}) WITH CHECK ({predicate});");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ine_verifications");
        }
    }
}
