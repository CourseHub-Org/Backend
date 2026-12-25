using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourseHub.DAL.Migrations
{
    /// <inheritdoc />
    public partial class RemoveSelfLikes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Remove self-likes while retaining any stars or written reviews.
            migrationBuilder.Sql("""
                DELETE f FROM ResourceFeedback AS f
                INNER JOIN Resources AS r ON r.Id = f.ResourceId
                WHERE f.UserId = r.UploadedById AND f.Liked = 1
                  AND f.Stars IS NULL AND NULLIF(LTRIM(RTRIM(f.Review)), '') IS NULL;
                UPDATE f SET Liked = 0
                FROM ResourceFeedback AS f
                INNER JOIN Resources AS r ON r.Id = f.ResourceId
                WHERE f.UserId = r.UploadedById AND f.Liked = 1;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Removed self-likes cannot be reconstructed.
        }
    }
}
