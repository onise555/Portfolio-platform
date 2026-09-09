using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class ShareLinkPitch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Backfilled with the empty pitch the writer actually produces, not the empty string
            // EF scaffolds. JsonStore serializes with DefaultIgnoreCondition.WhenWritingNull, so
            // a Pitch that re-says neither field is the two characters below - and "" is not JSON,
            // so the first read of every share link that already exists would have thrown on it.
            //
            // Third time this trap has been laid in this repository, after ContentLanguage and
            // ShareLinkFilter, and it is invisible to the suite by construction: the SQLite
            // harness builds its schema with EnsureCreated and never runs a migration at all. It
            // would appear on the deploy and nowhere before it. MigrationRules now reads these
            // files and fails on a JSON column defaulted to the empty string, so the fourth time
            // is a red test rather than an outage.
            //
            // The value is also the honest one: a link created before this field said nothing
            // about who its owner is, and saying nothing is exactly what an empty pitch means.
            migrationBuilder.AddColumn<string>(
                name: "PitchJson",
                table: "ShareLinks",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "{}");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PitchJson",
                table: "ShareLinks");
        }
    }
}
