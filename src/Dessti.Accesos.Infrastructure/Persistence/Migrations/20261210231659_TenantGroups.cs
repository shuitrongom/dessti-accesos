using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "active_tenant_id",
                table: "users",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_group",
                table: "tenants",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "legal_name",
                table: "tenants",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "parent_tenant_id",
                table: "tenants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rfc",
                table: "tenants",
                type: "character varying(13)",
                maxLength: 13,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_tenants_parent_tenant_id",
                table: "tenants",
                column: "parent_tenant_id");

            migrationBuilder.AddForeignKey(
                name: "fk_tenants_tenants_parent_tenant_id",
                table: "tenants",
                column: "parent_tenant_id",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Rol del administrador de grupo (en producción no corre la semilla).
            migrationBuilder.Sql(
                "INSERT INTO roles (id, name, normalized_name, concurrency_stamp) " +
                "SELECT gen_random_uuid(), 'GroupAdmin', 'GROUPADMIN', gen_random_uuid()::text " +
                "WHERE NOT EXISTS (SELECT 1 FROM roles WHERE normalized_name = 'GROUPADMIN');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_tenants_tenants_parent_tenant_id",
                table: "tenants");

            migrationBuilder.DropIndex(
                name: "ix_tenants_parent_tenant_id",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "active_tenant_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "is_group",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "legal_name",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "parent_tenant_id",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "rfc",
                table: "tenants");
        }
    }
}
