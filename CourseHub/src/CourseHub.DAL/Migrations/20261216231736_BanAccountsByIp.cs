using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class BanAccountsByIp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsBanned",
                table: "Users",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsIpBanned",
                table: "Users",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "LastKnownIpAddress",
                table: "Users",
                type: "nvarchar(45)",
                maxLength: 45,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsBanned",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "IsIpBanned",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "LastKnownIpAddress",
                table: "Users");
        }
    }
}
