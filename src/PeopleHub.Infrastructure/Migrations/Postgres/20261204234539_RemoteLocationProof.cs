using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PeopleHub.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class RemoteLocationProof : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LocationAt",
                table: "AttendanceRecord",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LocationCheck",
                table: "AttendanceRecord",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "LocationDistanceBandM",
                table: "AttendanceRecord",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocationRaw",
                table: "AttendanceRecord",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RemoteGpsConsent",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EmployeeId = table.Column<int>(type: "integer", nullable: false),
                    ConsentedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Revision = table.Column<string>(type: "text", nullable: true, defaultValue: ""),
                    TenantId = table.Column<int>(type: "integer", nullable: false, defaultValue: 1)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RemoteGpsConsent", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RemoteGpsConsent_Employee_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employee",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RemoteGpsConsent_EmployeeId",
                table: "RemoteGpsConsent",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_RemoteGpsConsent_TenantId",
                table: "RemoteGpsConsent",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RemoteGpsConsent");

            migrationBuilder.DropColumn(
                name: "LocationAt",
                table: "AttendanceRecord");

            migrationBuilder.DropColumn(
                name: "LocationCheck",
                table: "AttendanceRecord");

            migrationBuilder.DropColumn(
                name: "LocationDistanceBandM",
                table: "AttendanceRecord");

            migrationBuilder.DropColumn(
                name: "LocationRaw",
                table: "AttendanceRecord");
        }
    }
}
