using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PeopleHub.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class LedgerHubD2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LedgerAccountMapping",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    Component = table.Column<string>(type: "text", nullable: false),
                    AccountCode = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Revision = table.Column<string>(type: "text", nullable: true, defaultValue: "")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedgerAccountMapping", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LedgerHubConnection",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    BaseUrl = table.Column<string>(type: "text", nullable: false),
                    CompanyId = table.Column<string>(type: "text", nullable: false),
                    KeyId = table.Column<string>(type: "text", nullable: false),
                    ApiKey = table.Column<string>(type: "text", nullable: false),
                    SigningSecret = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    PairedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    PairedBy = table.Column<string>(type: "text", nullable: false),
                    LastDeliveryAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    LastDeliveryNote = table.Column<string>(type: "text", nullable: true),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Revision = table.Column<string>(type: "text", nullable: true, defaultValue: "")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedgerHubConnection", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LedgerPayrollPosting",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    RunId = table.Column<int>(type: "integer", nullable: false),
                    CalcVersion = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Detail = table.Column<string>(type: "text", nullable: false),
                    EventKey = table.Column<string>(type: "text", nullable: false),
                    TotalDebit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    NetPayable = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Revision = table.Column<string>(type: "text", nullable: true, defaultValue: "")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedgerPayrollPosting", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerAccountMapping_TenantId",
                table: "LedgerAccountMapping",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_LedgerAccountMapping_TenantId_Component",
                table: "LedgerAccountMapping",
                columns: new[] { "TenantId", "Component" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LedgerHubConnection_TenantId",
                table: "LedgerHubConnection",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LedgerPayrollPosting_TenantId",
                table: "LedgerPayrollPosting",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_LedgerPayrollPosting_TenantId_RunId_CalcVersion",
                table: "LedgerPayrollPosting",
                columns: new[] { "TenantId", "RunId", "CalcVersion" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LedgerAccountMapping");

            migrationBuilder.DropTable(
                name: "LedgerHubConnection");

            migrationBuilder.DropTable(
                name: "LedgerPayrollPosting");
        }
    }
}
