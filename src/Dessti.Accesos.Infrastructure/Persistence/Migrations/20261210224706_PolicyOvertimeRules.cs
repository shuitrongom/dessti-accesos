using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PolicyOvertimeRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "overtime_rounding_minutes",
                table: "attendance_policies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "overtime_threshold_minutes",
                table: "attendance_policies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "require_overtime_authorization",
                table: "attendance_policies",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "overtime_rounding_minutes",
                table: "attendance_policies");

            migrationBuilder.DropColumn(
                name: "overtime_threshold_minutes",
                table: "attendance_policies");

            migrationBuilder.DropColumn(
                name: "require_overtime_authorization",
                table: "attendance_policies");
        }
    }
}
