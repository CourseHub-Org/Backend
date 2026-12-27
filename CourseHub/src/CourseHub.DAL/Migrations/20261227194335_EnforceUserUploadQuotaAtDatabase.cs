using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class EnforceUserUploadQuotaAtDatabase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UserUploadQuotas",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    UsedBytes = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserUploadQuotas", x => x.UserId);
                    table.CheckConstraint("CK_UserUploadQuotas_UsedBytes_NonNegative", "[UsedBytes] >= 0");
                    table.ForeignKey(
                        name: "FK_UserUploadQuotas_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                INSERT INTO [UserUploadQuotas] ([UserId], [UsedBytes])
                SELECT userRow.[Id], COALESCE(SUM(resource.[FileSize]), 0)
                FROM [Users] AS userRow
                LEFT JOIN [Resources] AS resource ON resource.[UploadedById] = userRow.[Id]
                GROUP BY userRow.[Id];
                """);

            migrationBuilder.Sql("""
                CREATE TRIGGER [dbo].[TR_Users_CreateUploadQuota]
                ON [dbo].[Users]
                AFTER INSERT
                AS
                BEGIN
                    SET NOCOUNT ON;
                    INSERT INTO [UserUploadQuotas] ([UserId], [UsedBytes])
                    SELECT insertedUser.[Id], 0
                    FROM inserted AS insertedUser
                    WHERE NOT EXISTS (
                        SELECT 1 FROM [UserUploadQuotas] AS quota WHERE quota.[UserId] = insertedUser.[Id]);
                END;
                """);

            migrationBuilder.Sql("""
                CREATE TRIGGER [dbo].[TR_Resources_EnforceUserUploadQuota]
                ON [dbo].[Resources]
                AFTER INSERT, UPDATE, DELETE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    DECLARE @Changes TABLE ([UserId] nvarchar(450) NOT NULL PRIMARY KEY, [Delta] bigint NOT NULL);

                    ;WITH ResourceDeltas AS
                    (
                        SELECT [UploadedById] AS [UserId], CONVERT(bigint, [FileSize]) AS [Delta] FROM inserted
                        UNION ALL
                        SELECT [UploadedById] AS [UserId], -CONVERT(bigint, [FileSize]) AS [Delta] FROM deleted
                    )
                    INSERT INTO @Changes ([UserId], [Delta])
                    SELECT [UserId], SUM([Delta])
                    FROM ResourceDeltas
                    GROUP BY [UserId]
                    HAVING SUM([Delta]) <> 0;

                    IF EXISTS
                    (
                        SELECT 1
                        FROM @Changes AS changeRow
                        LEFT JOIN [UserUploadQuotas] AS quota WITH (UPDLOCK, HOLDLOCK)
                            ON quota.[UserId] = changeRow.[UserId]
                        WHERE quota.[UserId] IS NULL
                    )
                        THROW 51002, 'Upload quota row is missing for a resource uploader.', 1;

                    UPDATE quota WITH (UPDLOCK)
                    SET quota.[UsedBytes] = quota.[UsedBytes] + changeRow.[Delta]
                    FROM [UserUploadQuotas] AS quota
                    INNER JOIN @Changes AS changeRow ON changeRow.[UserId] = quota.[UserId]
                    WHERE changeRow.[Delta] <= 0 OR quota.[UsedBytes] <= 52428800 - changeRow.[Delta];

                    IF @@ROWCOUNT <> (SELECT COUNT(*) FROM @Changes)
                        THROW 51001, 'The per-user upload quota was exceeded.', 1;
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Resources_EnforceUserUploadQuota];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_Users_CreateUploadQuota];");
            migrationBuilder.DropTable(
                name: "UserUploadQuotas");
        }
    }
}
