using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class ShareLinkViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ShareLinkViews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShareLinkId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PortfolioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OpenedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Lens = table.Column<int>(type: "int", nullable: false),
                    Country = table.Column<string>(type: "nchar(2)", fixedLength: true, maxLength: 2, nullable: true),
                    ReferrerHost = table.Column<string>(type: "nvarchar(253)", maxLength: 253, nullable: true),
                    WorkSlug = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShareLinkViews", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShareLinkViews_PortfolioId",
                table: "ShareLinkViews",
                column: "PortfolioId");

            migrationBuilder.CreateIndex(
                name: "IX_ShareLinkViews_ShareLinkId_OpenedAt",
                table: "ShareLinkViews",
                columns: new[] { "ShareLinkId", "OpenedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShareLinkViews");
        }
    }
}
