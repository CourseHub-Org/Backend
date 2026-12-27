using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class MigrateRefreshTokensToIndexedTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RefreshTokens",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    TokenHash = table.Column<string>(type: "char(64)", nullable: false),
                    PreviousTokenHash = table.Column<string>(type: "char(64)", nullable: true),
                    ExpiresAtTicks = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefreshTokens", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_RefreshTokens_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_PreviousTokenHash",
                table: "RefreshTokens",
                column: "PreviousTokenHash",
                unique: true,
                filter: "[PreviousTokenHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_TokenHash",
                table: "RefreshTokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.Sql("""
                INSERT INTO [RefreshTokens] ([UserId], [TokenHash], [PreviousTokenHash], [ExpiresAtTicks])
                SELECT token.[UserId],
                       LEFT(token.[Value], CASE WHEN separators.[FirstSeparator] > 0 THEN separators.[FirstSeparator] - 1 ELSE 0 END),
                       NULLIF(SUBSTRING(token.[Value], separators.[SecondSeparator] + 1,
                           CASE WHEN separators.[ThirdSeparator] > separators.[SecondSeparator]
                               THEN separators.[ThirdSeparator] - separators.[SecondSeparator] - 1 ELSE 0 END), N''),
                       TRY_CONVERT(bigint, SUBSTRING(token.[Value], separators.[FirstSeparator] + 1,
                           CASE WHEN separators.[SecondSeparator] > separators.[FirstSeparator]
                               THEN separators.[SecondSeparator] - separators.[FirstSeparator] - 1 ELSE 0 END))
                FROM [UserTokens] AS token
                CROSS APPLY (SELECT CHARINDEX(N'|', token.[Value]) AS [FirstSeparator]) AS firstSeparator
                CROSS APPLY (SELECT CHARINDEX(N'|', token.[Value], firstSeparator.[FirstSeparator] + 1) AS [SecondSeparator]) AS secondSeparator
                CROSS APPLY (SELECT CHARINDEX(N'|', token.[Value], secondSeparator.[SecondSeparator] + 1) AS [ThirdSeparator]) AS thirdSeparator
                CROSS APPLY (SELECT firstSeparator.[FirstSeparator], secondSeparator.[SecondSeparator], thirdSeparator.[ThirdSeparator]) AS separators
                WHERE token.[LoginProvider] = N'CourseHub'
                  AND token.[Name] = N'refreshToken'
                  AND token.[Value] IS NOT NULL
                  AND separators.[FirstSeparator] > 1
                  AND separators.[SecondSeparator] > separators.[FirstSeparator]
                  AND separators.[ThirdSeparator] > separators.[SecondSeparator]
                  AND TRY_CONVERT(bigint, SUBSTRING(token.[Value], separators.[FirstSeparator] + 1,
                      separators.[SecondSeparator] - separators.[FirstSeparator] - 1)) IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RefreshTokens");
        }
    }
}
