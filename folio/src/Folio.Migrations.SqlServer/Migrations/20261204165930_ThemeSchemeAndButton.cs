using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class ThemeSchemeAndButton : Migration
    {
        /// <summary>
        /// The two columns, with the themes already stored filled as they behaved: opening light,
        /// the primary button in ink. The generated empty default would not read back as either.
        /// </summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DefaultScheme",
                table: "PresentationProfiles",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Light");

            migrationBuilder.AddColumn<string>(
                name: "PrimaryFill",
                table: "PresentationProfiles",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Ink");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DefaultScheme",
                table: "PresentationProfiles");

            migrationBuilder.DropColumn(
                name: "PrimaryFill",
                table: "PresentationProfiles");
        }
    }
}
