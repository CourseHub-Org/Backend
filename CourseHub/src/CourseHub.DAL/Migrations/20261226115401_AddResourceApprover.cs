using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    public partial class AddResourceApprover : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApprovedById",
                table: "Resources",
                type: "nvarchar(450)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Resources_ApprovedById",
                table: "Resources",
                column: "ApprovedById");

            migrationBuilder.AddForeignKey(
                name: "FK_Resources_Users_ApprovedById",
                table: "Resources",
                column: "ApprovedById",
                principalTable: "Users",
                principalColumn: "Id");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_Resources_Users_ApprovedById", table: "Resources");
            migrationBuilder.DropIndex(name: "IX_Resources_ApprovedById", table: "Resources");
            migrationBuilder.DropColumn(name: "ApprovedById", table: "Resources");
        }
    }
}
