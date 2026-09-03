using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class ScheduledPublishAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ScheduledPublishAt",
                table: "WorkItems",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkItems_ScheduledPublishAt",
                table: "WorkItems",
                column: "ScheduledPublishAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WorkItems_ScheduledPublishAt",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "ScheduledPublishAt",
                table: "WorkItems");
        }
    }
}
