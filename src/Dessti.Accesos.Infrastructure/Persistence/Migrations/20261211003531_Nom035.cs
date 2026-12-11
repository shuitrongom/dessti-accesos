using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Nom035 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "nom035_surveys",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    guide = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    starts_on = table.Column<DateOnly>(type: "date", nullable: false),
                    ends_on = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_nom035_surveys", x => x.id);
                    table.ForeignKey(
                        name: "fk_nom035_surveys_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "nom035_responses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    survey_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    answers = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    serves_customers = table.Column<bool>(type: "boolean", nullable: false),
                    is_supervisor = table.Column<bool>(type: "boolean", nullable: false),
                    final_score = table.Column<int>(type: "integer", nullable: false),
                    final_level = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    requires_clinical = table.Column<bool>(type: "boolean", nullable: false),
                    submitted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_nom035_responses", x => x.id);
                    table.ForeignKey(
                        name: "fk_nom035_responses_employees_employee_id",
                        column: x => x.employee_id,
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_nom035_responses_nom035surveys_survey_id",
                        column: x => x.survey_id,
                        principalTable: "nom035_surveys",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_nom035_responses_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_nom035_responses_employee_id",
                table: "nom035_responses",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_nom035_responses_survey_id_employee_id",
                table: "nom035_responses",
                columns: new[] { "survey_id", "employee_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_nom035_responses_tenant_id",
                table: "nom035_responses",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_nom035_surveys_tenant_id_created_at_utc",
                table: "nom035_surveys",
                columns: new[] { "tenant_id", "created_at_utc" });

            const string predicate =
                "current_setting('app.bypass_rls', true) = 'on' OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid";
            foreach (var table in new[] { "nom035_surveys", "nom035_responses" })
            {
                migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"ALTER TABLE {table} FORCE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"CREATE POLICY tenant_isolation ON {table} USING ({predicate}) WITH CHECK ({predicate});");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "nom035_responses");

            migrationBuilder.DropTable(
                name: "nom035_surveys");
        }
    }
}
