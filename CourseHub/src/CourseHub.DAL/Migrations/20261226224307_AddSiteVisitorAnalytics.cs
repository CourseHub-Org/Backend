using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddSiteVisitorAnalytics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SiteVisitorDays",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VisitorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DayStartUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PageViews = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SiteVisitorDays", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SiteVisitors",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FirstSeenAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastSeenAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VisitCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SiteVisitors", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SiteVisitorDays_DayStartUtc",
                table: "SiteVisitorDays",
                column: "DayStartUtc");

            migrationBuilder.CreateIndex(
                name: "IX_SiteVisitorDays_VisitorId_DayStartUtc",
                table: "SiteVisitorDays",
                columns: new[] { "VisitorId", "DayStartUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SiteVisitors_FirstSeenAtUtc",
                table: "SiteVisitors",
                column: "FirstSeenAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_SiteVisitors_LastSeenAtUtc",
                table: "SiteVisitors",
                column: "LastSeenAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SiteVisitorDays");

            migrationBuilder.DropTable(
                name: "SiteVisitors");
        }
    }
}
