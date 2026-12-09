using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccessEventAuditTrail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ip_address",
                table: "access_events",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "self_service",
                table: "access_events",
                type: "boolean",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_access_events_tenant_id_occurred_at_utc",
                table: "access_events",
                columns: new[] { "tenant_id", "occurred_at_utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_access_events_tenant_id_occurred_at_utc",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "ip_address",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "self_service",
                table: "access_events");
        }
    }
}
