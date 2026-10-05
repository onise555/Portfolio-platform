using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AssistantSwitch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AssistantEnabled",
                table: "SiteSettings",
                type: "INTEGER",
                nullable: false,
                // On for every site that exists already: the assistant was offered to their
                // visitors before the switch existed, and adding a switch must not turn it off.
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AssistantEnabled",
                table: "SiteSettings");
        }
    }
}
