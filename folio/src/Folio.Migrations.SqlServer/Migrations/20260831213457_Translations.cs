using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class Translations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Backfilled with the empty list the writer actually produces, not the empty string
            // EF scaffolds. This column is read through JsonStore.Read<List<T>>, and "" is not a
            // JSON document: it throws. Every row that existed before this migration would have
            // failed to load on the first request that touched it - and for this column that is
            // not a degraded page, it is the whole aggregate refusing to materialise.
            //
            // Invisible to every suite here by construction: the SQLite harness builds its schema
            // with EnsureCreated and never executes a migration, so the file is never run until
            // the deploy. Found by MigrationRules, which reads these files as text, on its first
            // run - after the same mistake had been made and hand-caught three times.
            migrationBuilder.AddColumn<string>(
                name: "TranslationsJson",
                table: "WorkItems",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TranslationsJson",
                table: "WorkItems");
        }
    }
}
