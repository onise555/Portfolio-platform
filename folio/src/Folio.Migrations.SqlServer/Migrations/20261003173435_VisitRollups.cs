using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class VisitRollups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VisitDailyRollups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PortfolioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Visits = table.Column<int>(type: "int", nullable: false),
                    UniqueSessions = table.Column<int>(type: "int", nullable: false),
                    TopPagesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    TopReferrersJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CountriesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CvDownloads = table.Column<int>(type: "int", nullable: false),
                    AvgDwellMs = table.Column<int>(type: "int", nullable: false),
                    ComputedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisitDailyRollups", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VisitDailyRollups_PortfolioId_Date",
                table: "VisitDailyRollups",
                columns: new[] { "PortfolioId", "Date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VisitDailyRollups");
        }
    }
}
