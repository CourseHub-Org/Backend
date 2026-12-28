using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class PruneAuditLogsToCriticalActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM [AuditLogs]
                WHERE NOT (
                    ([HttpMethod] = 'POST' AND [Path] IN ('/api/resources', '/api/resources/drive-link', '/api/subjects'))
                    OR ([HttpMethod] IN ('PUT', 'DELETE') AND [Path] LIKE '/api/resources/%'
                        AND TRY_CONVERT(int, SUBSTRING([Path], LEN('/api/resources/') + 1, 500)) IS NOT NULL)
                    OR ([HttpMethod] IN ('PUT', 'DELETE') AND [Path] LIKE '/api/subjects/%'
                        AND TRY_CONVERT(int, SUBSTRING([Path], LEN('/api/subjects/') + 1, 500)) IS NOT NULL)
                    OR ([HttpMethod] = 'PUT' AND [Path] LIKE '/api/admin/students/%/ban')
                    OR ([HttpMethod] = 'DELETE' AND [Path] LIKE '/api/admin/students/%'
                        AND TRY_CONVERT(uniqueidentifier, SUBSTRING([Path], LEN('/api/admin/students/') + 1, 500)) IS NOT NULL)
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
