using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class UniqueResourceTitlesPerSubject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NormalizedTitle",
                table: "Resources",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true,
                computedColumnSql: "UPPER(LTRIM(RTRIM([Title])))",
                stored: true);

            // Keep the oldest title and give existing duplicates distinct names before adding the index.
            migrationBuilder.Sql("""
                DECLARE @id int, @subject int, @title nvarchar(200), @candidate nvarchar(200), @suffix nvarchar(40), @attempt int;
                DECLARE duplicates CURSOR LOCAL STATIC READ_ONLY FOR
                    SELECT Id, SubjectId, Title FROM (
                        SELECT Id, SubjectId, Title,
                            ROW_NUMBER() OVER (PARTITION BY SubjectId, NormalizedTitle ORDER BY Id) AS rn
                        FROM Resources
                    ) AS ranked WHERE rn > 1 ORDER BY Id;
                OPEN duplicates;
                FETCH NEXT FROM duplicates INTO @id, @subject, @title;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    SET @attempt = 0;
                    WHILE 1 = 1
                    BEGIN
                        SET @suffix = CONCAT(N' [#', @id, CASE WHEN @attempt = 0 THEN N'' ELSE CONCAT(N'-', @attempt) END, N']');
                        SET @candidate = CONCAT(LEFT(@title, 200 - LEN(@suffix)), @suffix);
                        IF NOT EXISTS (SELECT 1 FROM Resources WHERE SubjectId = @subject AND Id <> @id
                            AND NormalizedTitle = UPPER(LTRIM(RTRIM(@candidate)))) BREAK;
                        SET @attempt = @attempt + 1;
                    END;
                    UPDATE Resources SET Title = @candidate WHERE Id = @id;
                    FETCH NEXT FROM duplicates INTO @id, @subject, @title;
                END;
                CLOSE duplicates;
                DEALLOCATE duplicates;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Resources_SubjectId_NormalizedTitle",
                table: "Resources",
                columns: new[] { "SubjectId", "NormalizedTitle" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Resources_SubjectId_NormalizedTitle",
                table: "Resources");

            migrationBuilder.DropColumn(
                name: "NormalizedTitle",
                table: "Resources");
        }
    }
}
