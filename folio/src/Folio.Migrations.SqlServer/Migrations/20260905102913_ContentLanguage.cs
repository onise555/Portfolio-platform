using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class ContentLanguage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Backfilled to English rather than to an empty string, which is what EF scaffolds
            // and which is not a language. Every row that exists when this runs was written under
            // the assumption that its language was English, so "en" preserves exactly the
            // behaviour those rows already had.
            migrationBuilder.AddColumn<string>(
                name: "PrimaryLanguage",
                table: "WorkItems",
                type: "nvarchar(8)",
                maxLength: 8,
                nullable: false,
                defaultValue: "en");

            migrationBuilder.AddColumn<string>(
                name: "DefaultLocale",
                table: "Portfolios",
                type: "nvarchar(8)",
                maxLength: 8,
                nullable: false,
                defaultValue: "en");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PrimaryLanguage",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "DefaultLocale",
                table: "Portfolios");
        }
    }
}
