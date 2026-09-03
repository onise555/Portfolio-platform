using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class ThreadSlug : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Slug",
                table: "Threads",
                type: "TEXT",
                maxLength: 80,
                nullable: false,
                defaultValue: "");


            // Backfill before the unique index, or this migration fails on the first database
            // that has two threads in one portfolio: the column lands NOT NULL with an empty
            // default, and two empty strings under a unique (PortfolioId, Slug) is a collision.
            // Derived from the row's own id so the value is deterministic and distinct without
            // needing to know anything about the data.
            migrationBuilder.Sql(
                "UPDATE Threads SET Slug = 'thread-' || " +
                "lower(substr(replace(CAST(Id AS TEXT), '-', ''), 1, 8)) " +
                "WHERE Slug IS NULL OR Slug = '';");

            migrationBuilder.CreateIndex(
                name: "IX_Threads_PortfolioId_Slug",
                table: "Threads",
                columns: new[] { "PortfolioId", "Slug" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Threads_PortfolioId_Slug",
                table: "Threads");

            migrationBuilder.DropColumn(
                name: "Slug",
                table: "Threads");
        }
    }
}
