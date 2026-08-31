using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LensCreditsAwards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AwardsJson",
                table: "Portfolios");

            migrationBuilder.AddColumn<string>(
                name: "AwardsJson",
                table: "WorkItems",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AwardsJson",
                table: "WorkItems");

            migrationBuilder.AddColumn<string>(
                name: "AwardsJson",
                table: "Portfolios",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }
    }
}
