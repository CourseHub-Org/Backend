using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddProfileChangeRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProfileChangeRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    PreviousFullName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    PreviousStudentCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    PreviousSpecializationId = table.Column<int>(type: "int", nullable: true),
                    RequestedFullName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    RequestedStudentCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    RequestedSpecializationId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ReviewedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RejectionReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfileChangeRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProfileChangeRequests_Specializations_PreviousSpecializationId",
                        column: x => x.PreviousSpecializationId,
                        principalTable: "Specializations",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProfileChangeRequests_Specializations_RequestedSpecializationId",
                        column: x => x.RequestedSpecializationId,
                        principalTable: "Specializations",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProfileChangeRequests_Users_ReviewedById",
                        column: x => x.ReviewedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProfileChangeRequests_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProfileChangeRequests_PreviousSpecializationId",
                table: "ProfileChangeRequests",
                column: "PreviousSpecializationId");

            migrationBuilder.CreateIndex(
                name: "IX_ProfileChangeRequests_RequestedSpecializationId",
                table: "ProfileChangeRequests",
                column: "RequestedSpecializationId");

            migrationBuilder.CreateIndex(
                name: "IX_ProfileChangeRequests_ReviewedById",
                table: "ProfileChangeRequests",
                column: "ReviewedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProfileChangeRequests_Status_CreatedAtUtc",
                table: "ProfileChangeRequests",
                columns: new[] { "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ProfileChangeRequests_UserId_CreatedAtUtc",
                table: "ProfileChangeRequests",
                columns: new[] { "UserId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProfileChangeRequests");
        }
    }
}
