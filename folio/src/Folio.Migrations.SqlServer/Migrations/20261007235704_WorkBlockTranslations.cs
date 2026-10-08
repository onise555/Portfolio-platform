using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class WorkBlockTranslations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BlockTranslationsJson",
                table: "WorkItems",
                type: "nvarchar(max)",
                nullable: false,
                // An empty list for every piece that exists: an empty string is not JSON, and the
                // converter would refuse to read the row back.
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BlockTranslationsJson",
                table: "WorkItems");
        }
    }
}
