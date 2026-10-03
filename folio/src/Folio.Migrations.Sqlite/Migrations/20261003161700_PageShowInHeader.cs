using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class PageShowInHeader : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ShowInHeader",
                table: "Pages",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Pages_PortfolioId_ShowInHeader_Order",
                table: "Pages",
                columns: new[] { "PortfolioId", "ShowInHeader", "Order" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Pages_PortfolioId_ShowInHeader_Order",
                table: "Pages");

            migrationBuilder.DropColumn(
                name: "ShowInHeader",
                table: "Pages");
        }
    }
}
