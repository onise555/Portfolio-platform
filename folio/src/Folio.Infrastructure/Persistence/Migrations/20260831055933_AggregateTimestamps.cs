using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AggregateTimestamps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "WorkItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "WorkItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "Tools",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "Tools",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "Threads",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "Threads",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "Technologies",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "Technologies",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "Tags",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "Tags",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "ShareLinks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "ShareLinks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "PresentationProfiles",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "PresentationProfiles",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "Portfolios",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "Portfolios",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "MediaAssets",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "MediaAssets",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "Feedbacks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "Feedbacks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "Disciplines",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "Disciplines",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "CreatedAtUtc",
                table: "ContentSnapshots",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedAtUtc",
                table: "ContentSnapshots",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "WorkItems");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Tools");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "Tools");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Threads");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "Threads");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Technologies");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "Technologies");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Tags");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "Tags");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "ShareLinks");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "ShareLinks");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "PresentationProfiles");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "PresentationProfiles");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Portfolios");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "Portfolios");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Feedbacks");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "Feedbacks");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Disciplines");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "Disciplines");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "ContentSnapshots");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "ContentSnapshots");
        }
    }
}
