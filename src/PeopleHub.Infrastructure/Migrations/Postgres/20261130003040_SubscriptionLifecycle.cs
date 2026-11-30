using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PeopleHub.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class SubscriptionLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPaid",
                table: "CompanySubscription",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "LegalHold",
                table: "CompanySubscription",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "LegalHoldReason",
                table: "CompanySubscription",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PastDueSince",
                table: "CompanySubscription",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PendingPlanId",
                table: "CompanySubscription",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SuspendedOn",
                table: "CompanySubscription",
                type: "timestamp without time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsPaid",
                table: "CompanySubscription");

            migrationBuilder.DropColumn(
                name: "LegalHold",
                table: "CompanySubscription");

            migrationBuilder.DropColumn(
                name: "LegalHoldReason",
                table: "CompanySubscription");

            migrationBuilder.DropColumn(
                name: "PastDueSince",
                table: "CompanySubscription");

            migrationBuilder.DropColumn(
                name: "PendingPlanId",
                table: "CompanySubscription");

            migrationBuilder.DropColumn(
                name: "SuspendedOn",
                table: "CompanySubscription");
        }
    }
}
