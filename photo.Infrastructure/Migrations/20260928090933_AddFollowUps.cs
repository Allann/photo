using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace photo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFollowUps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_post_work_id",
                table: "post");

            migrationBuilder.AddColumn<int>(
                name: "follows_version_number",
                table: "post",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_post_group_id_version_id",
                table: "post",
                columns: new[] { "group_id", "version_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_post_work_id_group_id",
                table: "post",
                columns: new[] { "work_id", "group_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_post_group_id_version_id",
                table: "post");

            migrationBuilder.DropIndex(
                name: "IX_post_work_id_group_id",
                table: "post");

            migrationBuilder.DropColumn(
                name: "follows_version_number",
                table: "post");

            migrationBuilder.CreateIndex(
                name: "IX_post_work_id",
                table: "post",
                column: "work_id");
        }
    }
}
