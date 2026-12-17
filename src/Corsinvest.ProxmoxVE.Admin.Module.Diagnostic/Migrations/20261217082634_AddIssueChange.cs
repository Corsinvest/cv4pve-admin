using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Migrations
{
    /// <inheritdoc />
    public partial class AddIssueChange : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Resolved",
                schema: "diagnostic",
                table: "JobResults",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Change",
                schema: "diagnostic",
                table: "JobDetails",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FirstSeen",
                schema: "diagnostic",
                table: "JobDetails",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Resolved",
                schema: "diagnostic",
                table: "JobResults");

            migrationBuilder.DropColumn(
                name: "Change",
                schema: "diagnostic",
                table: "JobDetails");

            migrationBuilder.DropColumn(
                name: "FirstSeen",
                schema: "diagnostic",
                table: "JobDetails");
        }
    }
}
