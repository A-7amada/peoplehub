using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PeopleHub.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class PlanCatalogueAndGrace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BillingPeriod",
                table: "Plan",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "Plan",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "GraceDays",
                table: "Plan",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "GracePercent",
                table: "Plan",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsFinal",
                table: "Plan",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsQuote",
                table: "Plan",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "Plan",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "OverCapSince",
                table: "CompanySubscription",
                type: "timestamp without time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BillingPeriod",
                table: "Plan");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "Plan");

            migrationBuilder.DropColumn(
                name: "GraceDays",
                table: "Plan");

            migrationBuilder.DropColumn(
                name: "GracePercent",
                table: "Plan");

            migrationBuilder.DropColumn(
                name: "IsFinal",
                table: "Plan");

            migrationBuilder.DropColumn(
                name: "IsQuote",
                table: "Plan");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Plan");

            migrationBuilder.DropColumn(
                name: "OverCapSince",
                table: "CompanySubscription");
        }
    }
}
