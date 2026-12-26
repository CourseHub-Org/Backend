using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class CreateStudentAfterEmailVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Remove abandoned accounts created by pre-OTP-first registration versions.
            migrationBuilder.Sql("DELETE FROM [Users] WHERE [EmailConfirmed] = 0 AND [Id] IN (SELECT ur.[UserId] FROM [UserRoles] ur INNER JOIN [Roles] r ON r.[Id] = ur.[RoleId] WHERE r.[NormalizedName] = N'STUDENT')");

            migrationBuilder.CreateTable(
                name: "PendingRegistrations",
                columns: table => new
                {
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    StudentCode = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    EnrollmentYear = table.Column<short>(type: "smallint", nullable: false),
                    SpecializationId = table.Column<int>(type: "int", nullable: true),
                    VerificationCodeHash = table.Column<string>(type: "char(64)", nullable: false),
                    VerificationCodeExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VerificationAttempts = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastKnownIpAddress = table.Column<string>(type: "nvarchar(45)", maxLength: 45, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PendingRegistrations", x => x.Email);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PendingRegistrations_StudentCode",
                table: "PendingRegistrations",
                column: "StudentCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PendingRegistrations_VerificationCodeExpiresAtUtc",
                table: "PendingRegistrations",
                column: "VerificationCodeExpiresAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PendingRegistrations");
        }
    }
}
