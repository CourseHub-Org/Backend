using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddResourceFeedbackAndCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Resources_Category",
                table: "Resources");

            migrationBuilder.CreateTable(
                name: "ResourceFeedback",
                columns: table => new
                {
                    ResourceId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Stars = table.Column<int>(type: "int", nullable: true),
                    Liked = table.Column<bool>(type: "bit", nullable: false),
                    Review = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResourceFeedback", x => new { x.ResourceId, x.UserId });
                    table.CheckConstraint("CK_ResourceFeedback_Stars", "[Stars] IS NULL OR [Stars] BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_ResourceFeedback_Resources_ResourceId",
                        column: x => x.ResourceId,
                        principalTable: "Resources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ResourceFeedback_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Resources_Category",
                table: "Resources",
                sql: "[Category] IN ('LectureNotes','Summary','PreviousExam','UserCreatedExam','QuestionBank','SolvedQuestions','Quiz','Assignment','AssignmentSolution','LabSheet')");

            migrationBuilder.CreateIndex(
                name: "IX_ResourceFeedback_UserId",
                table: "ResourceFeedback",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ResourceFeedback");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Resources_Category",
                table: "Resources");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Resources_Category",
                table: "Resources",
                sql: "[Category] IN ('LectureNotes','Summary','PreviousExam','UserCreatedExam')");
        }
    }
}
