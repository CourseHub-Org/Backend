using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialResourceCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Resources_Category",
                table: "Resources");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Resources_Category",
                table: "Resources",
                sql: "[Category] IN ('LectureNotes','Summary','PreviousExam','UserCreatedExam','QuestionBank','SolvedQuestions','Quiz','Assignment','AssignmentSolution','LabSheet','Material')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Resources_Category",
                table: "Resources");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Resources_Category",
                table: "Resources",
                sql: "[Category] IN ('LectureNotes','Summary','PreviousExam','UserCreatedExam','QuestionBank','SolvedQuestions','Quiz','Assignment','AssignmentSolution','LabSheet')");
        }
    }
}
