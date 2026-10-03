using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class Visits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VisitSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    PortfolioId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SessionId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    StartedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    LastSeenAt = table.Column<long>(type: "INTEGER", nullable: false),
                    Country = table.Column<string>(type: "TEXT", fixedLength: true, maxLength: 2, nullable: true),
                    Device = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Viewport = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Connection = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                    ReferrerHost = table.Column<string>(type: "TEXT", maxLength: 253, nullable: true),
                    UtmJson = table.Column<string>(type: "TEXT", nullable: true),
                    IsReturning = table.Column<bool>(type: "INTEGER", nullable: false),
                    TotalDwellMs = table.Column<int>(type: "INTEGER", nullable: false),
                    Score = table.Column<double>(type: "REAL", nullable: false),
                    ConcurrencyStamp = table.Column<Guid>(type: "TEXT", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    EventsJson = table.Column<string>(type: "TEXT", nullable: false),
                    PathJson = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisitSessions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VisitSessions_LastSeenAt",
                table: "VisitSessions",
                column: "LastSeenAt");

            migrationBuilder.CreateIndex(
                name: "IX_VisitSessions_PortfolioId_LastSeenAt",
                table: "VisitSessions",
                columns: new[] { "PortfolioId", "LastSeenAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VisitSessions_PortfolioId_SessionId",
                table: "VisitSessions",
                columns: new[] { "PortfolioId", "SessionId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VisitSessions");
        }
    }
}
