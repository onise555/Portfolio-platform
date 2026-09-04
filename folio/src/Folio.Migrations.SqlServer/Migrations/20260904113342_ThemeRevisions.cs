using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class ThemeRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "Profile",
                table: "ContentSnapshots",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContentSnapshots_Profile_Revision",
                table: "ContentSnapshots",
                columns: new[] { "Profile", "Revision" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ContentSnapshots_Profile_Revision",
                table: "ContentSnapshots");

            migrationBuilder.DropColumn(
                name: "Profile",
                table: "ContentSnapshots");
        }
    }
}
