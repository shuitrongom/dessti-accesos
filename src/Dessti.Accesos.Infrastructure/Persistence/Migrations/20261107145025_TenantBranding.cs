using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantBranding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "logo_path",
                table: "tenants");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "logo_updated_at_utc",
                table: "tenants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "tenant_logos",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenant_logos", x => x.tenant_id);
                    table.CheckConstraint("ck_tenant_logos_size", "octet_length(content) <= 524288");
                    table.ForeignKey(
                        name: "fk_tenant_logos_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Misma política de aislamiento por empresa que el resto de las tablas (ver TenantRowLevelSecurity).
            const string predicate =
                "current_setting('app.bypass_rls', true) = 'on' OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid";
            migrationBuilder.Sql("ALTER TABLE tenant_logos ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("ALTER TABLE tenant_logos FORCE ROW LEVEL SECURITY;");
            migrationBuilder.Sql($"CREATE POLICY tenant_isolation ON tenant_logos USING ({predicate}) WITH CHECK ({predicate});");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenant_logos");

            migrationBuilder.DropColumn(
                name: "logo_updated_at_utc",
                table: "tenants");

            migrationBuilder.AddColumn<string>(
                name: "logo_path",
                table: "tenants",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }
    }
}
