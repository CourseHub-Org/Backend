using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddRelatedFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ParentResourceId",
                table: "Resources",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Resources_ParentResourceId",
                table: "Resources",
                column: "ParentResourceId");

            migrationBuilder.AddForeignKey(
                name: "FK_Resources_Resources_ParentResourceId",
                table: "Resources",
                column: "ParentResourceId",
                principalTable: "Resources",
                principalColumn: "Id",
                onDelete: ReferentialAction.NoAction);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Resources_Resources_ParentResourceId",
                table: "Resources");

            migrationBuilder.DropIndex(
                name: "IX_Resources_ParentResourceId",
                table: "Resources");

            migrationBuilder.DropColumn(
                name: "ParentResourceId",
                table: "Resources");
        }
    }
}
