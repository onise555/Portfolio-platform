using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class Passkeys : Migration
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
                name: "PasskeysJson",
                table: "Users",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.CreateTable(
                name: "WebAuthnChallenges",
                columns: table => new
                {
                    Handle = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purpose = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    OptionsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebAuthnChallenges", x => x.Handle);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebAuthnChallenges_ExpiresAt",
                table: "WebAuthnChallenges",
                column: "ExpiresAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebAuthnChallenges");

            migrationBuilder.DropColumn(
                name: "PasskeysJson",
                table: "Users");
        }
    }
}
