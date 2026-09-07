using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class ShareLinkFilter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Backfilled with an empty filter rather than the empty string EF scaffolds. An empty
            // string is not JSON, and the first read of every share link that already exists would
            // have thrown on it - a fault no test here can see, because the SQLite harness builds
            // its schema with EnsureCreated and never runs a migration at all. It would have
            // appeared on the deploy and nowhere before it, which is what ADR-19 exists about.
            //
            // The value is also the honest one: a link created before this field meant "every
            // practice", and no terms is exactly what that means.
            migrationBuilder.AddColumn<string>(
                name: "FilterJson",
                table: "ShareLinks",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "{\"Facets\":[],\"Disciplines\":[],\"Tags\":[]}");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FilterJson",
                table: "ShareLinks");
        }
    }
}
