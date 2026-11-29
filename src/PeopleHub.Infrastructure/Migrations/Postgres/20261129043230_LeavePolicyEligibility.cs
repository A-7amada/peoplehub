using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PeopleHub.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class LeavePolicyEligibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EligibleBranchIds",
                table: "LeavePolicy",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "EligibleEmploymentTypes",
                table: "LeavePolicy",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "MinGrade",
                table: "LeavePolicy",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "PauseWhileOnLeave",
                table: "LeavePolicy",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ProrateOnExit",
                table: "LeavePolicy",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EligibleBranchIds",
                table: "LeavePolicy");

            migrationBuilder.DropColumn(
                name: "EligibleEmploymentTypes",
                table: "LeavePolicy");

            migrationBuilder.DropColumn(
                name: "MinGrade",
                table: "LeavePolicy");

            migrationBuilder.DropColumn(
                name: "PauseWhileOnLeave",
                table: "LeavePolicy");

            migrationBuilder.DropColumn(
                name: "ProrateOnExit",
                table: "LeavePolicy");
        }
    }
}
