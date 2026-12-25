using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddResourceQuestionsAndLeaderboard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AcceptedReportCount",
                table: "Users",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ResourceQuestions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceId = table.Column<int>(type: "int", nullable: false),
                    AuthorId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResourceQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ResourceQuestions_Resources_ResourceId",
                        column: x => x.ResourceId,
                        principalTable: "Resources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ResourceQuestions_Users_AuthorId",
                        column: x => x.AuthorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ResourceAnswers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    QuestionId = table.Column<int>(type: "int", nullable: false),
                    AuthorId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResourceAnswers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ResourceAnswers_ResourceQuestions_QuestionId",
                        column: x => x.QuestionId,
                        principalTable: "ResourceQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ResourceAnswers_Users_AuthorId",
                        column: x => x.AuthorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ResourceAnswers_AuthorId",
                table: "ResourceAnswers",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_ResourceAnswers_QuestionId_CreatedAt_Id",
                table: "ResourceAnswers",
                columns: new[] { "QuestionId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ResourceQuestions_AuthorId",
                table: "ResourceQuestions",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_ResourceQuestions_ResourceId_CreatedAt_Id",
                table: "ResourceQuestions",
                columns: new[] { "ResourceId", "CreatedAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ResourceAnswers");

            migrationBuilder.DropTable(
                name: "ResourceQuestions");

            migrationBuilder.DropColumn(
                name: "AcceptedReportCount",
                table: "Users");
        }
    }
}
