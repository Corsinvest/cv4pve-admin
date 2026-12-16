using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Corsinvest.ProxmoxVE.Admin.Module.AutoSnap.Migrations
{
    /// <inheritdoc />
    public partial class AddJobPingUrl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PingUrl",
                schema: "autosnap",
                table: "Jobs",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                collation: "case_insensitive");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PingUrl",
                schema: "autosnap",
                table: "Jobs");
        }
    }
}
