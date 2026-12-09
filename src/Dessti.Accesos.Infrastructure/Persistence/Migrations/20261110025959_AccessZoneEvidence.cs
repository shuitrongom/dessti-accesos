using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dessti.Accesos.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccessZoneEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "zone_kind",
                table: "access_events",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "zone_latitude",
                table: "access_events",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "zone_longitude",
                table: "access_events",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zone_name",
                table: "access_events",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "zone_radius_meters",
                table: "access_events",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "device_id",
                table: "access_attempts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zone_kind",
                table: "access_attempts",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "zone_latitude",
                table: "access_attempts",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "zone_longitude",
                table: "access_attempts",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zone_name",
                table: "access_attempts",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "zone_radius_meters",
                table: "access_attempts",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "zone_kind",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "zone_latitude",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "zone_longitude",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "zone_name",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "zone_radius_meters",
                table: "access_events");

            migrationBuilder.DropColumn(
                name: "device_id",
                table: "access_attempts");

            migrationBuilder.DropColumn(
                name: "zone_kind",
                table: "access_attempts");

            migrationBuilder.DropColumn(
                name: "zone_latitude",
                table: "access_attempts");

            migrationBuilder.DropColumn(
                name: "zone_longitude",
                table: "access_attempts");

            migrationBuilder.DropColumn(
                name: "zone_name",
                table: "access_attempts");

            migrationBuilder.DropColumn(
                name: "zone_radius_meters",
                table: "access_attempts");
        }
    }
}
