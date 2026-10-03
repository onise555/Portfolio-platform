using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.SqlServer.Migrations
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
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PortfolioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SessionId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Country = table.Column<string>(type: "nchar(2)", fixedLength: true, maxLength: 2, nullable: true),
                    Device = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Viewport = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Connection = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    ReferrerHost = table.Column<string>(type: "nvarchar(253)", maxLength: 253, nullable: true),
                    UtmJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsReturning = table.Column<bool>(type: "bit", nullable: false),
                    TotalDwellMs = table.Column<int>(type: "int", nullable: false),
                    Score = table.Column<double>(type: "float", nullable: false),
                    ConcurrencyStamp = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EventsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PathJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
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
