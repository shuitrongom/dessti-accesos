using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FaceSuite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "access_selfies",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    access_event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    access_attempt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    content_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    taken_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    review = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    match_score = table.Column<double>(type: "double precision", nullable: true),
                    liveness_passed = table.Column<bool>(type: "boolean", nullable: true),
                    reviewed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_access_selfies", x => x.id);
                    table.CheckConstraint("ck_access_selfies_size", "octet_length(content) <= 262144");
                    table.ForeignKey(
                        name: "fk_access_selfies_employees_employee_id",
                        column: x => x.employee_id,
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_access_selfies_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "face_enrollments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    enrolled_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    consent_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    consent_version = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_face_enrollments", x => x.id);
                    table.CheckConstraint("ck_face_enrollments_size", "octet_length(content) <= 262144");
                    table.ForeignKey(
                        name: "fk_face_enrollments_employees_employee_id",
                        column: x => x.employee_id,
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_face_enrollments_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_access_selfies_access_attempt_id",
                table: "access_selfies",
                column: "access_attempt_id");

            migrationBuilder.CreateIndex(
                name: "ix_access_selfies_access_event_id",
                table: "access_selfies",
                column: "access_event_id");

            migrationBuilder.CreateIndex(
                name: "ix_access_selfies_employee_id_taken_at_utc",
                table: "access_selfies",
                columns: new[] { "employee_id", "taken_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_access_selfies_taken_at_utc",
                table: "access_selfies",
                column: "taken_at_utc");

            migrationBuilder.CreateIndex(
                name: "ix_access_selfies_tenant_id",
                table: "access_selfies",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_face_enrollments_employee_id",
                table: "face_enrollments",
                column: "employee_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_face_enrollments_tenant_id",
                table: "face_enrollments",
                column: "tenant_id");

            // Aislamiento por empresa también en la base (Row-Level Security), igual que el resto de las tablas de negocio.
            const string predicate =
                "current_setting('app.bypass_rls', true) = 'on' OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid";
            foreach (var table in new[] { "face_enrollments", "access_selfies" })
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
                name: "access_selfies");

            migrationBuilder.DropTable(
                name: "face_enrollments");
        }
    }
}
