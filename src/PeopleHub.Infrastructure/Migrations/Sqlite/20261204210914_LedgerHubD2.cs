using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PeopleHub.Infrastructure.Migrations.Sqlite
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
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TenantId = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    Component = table.Column<string>(type: "TEXT", nullable: false),
                    AccountCode = table.Column<string>(type: "TEXT", nullable: false),
                    Actor = table.Column<string>(type: "TEXT", nullable: false),
                    At = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Revision = table.Column<string>(type: "TEXT", nullable: true, defaultValue: "")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedgerAccountMapping", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LedgerHubConnection",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TenantId = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    BaseUrl = table.Column<string>(type: "TEXT", nullable: false),
                    CompanyId = table.Column<string>(type: "TEXT", nullable: false),
                    KeyId = table.Column<string>(type: "TEXT", nullable: false),
                    ApiKey = table.Column<string>(type: "TEXT", nullable: false),
                    SigningSecret = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    PairedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    PairedBy = table.Column<string>(type: "TEXT", nullable: false),
                    LastDeliveryAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastDeliveryNote = table.Column<string>(type: "TEXT", nullable: true),
                    Actor = table.Column<string>(type: "TEXT", nullable: false),
                    At = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Revision = table.Column<string>(type: "TEXT", nullable: true, defaultValue: "")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedgerHubConnection", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LedgerPayrollPosting",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TenantId = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    RunId = table.Column<int>(type: "INTEGER", nullable: false),
                    CalcVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    Detail = table.Column<string>(type: "TEXT", nullable: false),
                    EventKey = table.Column<string>(type: "TEXT", nullable: false),
                    TotalDebit = table.Column<double>(type: "REAL", nullable: false),
                    NetPayable = table.Column<double>(type: "REAL", nullable: false),
                    Actor = table.Column<string>(type: "TEXT", nullable: false),
                    At = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Revision = table.Column<string>(type: "TEXT", nullable: true, defaultValue: "")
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
