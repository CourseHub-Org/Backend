using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class FlattenRelatedFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                WITH ResourceTree AS (
                    SELECT Id, Id AS RootId FROM Resources WHERE ParentResourceId IS NULL
                    UNION ALL
                    SELECT child.Id, tree.RootId
                    FROM Resources AS child
                    INNER JOIN ResourceTree AS tree ON child.ParentResourceId = tree.Id
                )
                UPDATE child SET ParentResourceId = tree.RootId
                FROM Resources AS child
                INNER JOIN ResourceTree AS tree ON child.Id = tree.Id
                WHERE child.ParentResourceId IS NOT NULL AND child.ParentResourceId <> tree.RootId
                OPTION (MAXRECURSION 32767);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The previous nesting cannot be recovered from the flattened relationships.
        }
    }
}
