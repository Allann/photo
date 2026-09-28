using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace photo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkLastVersionNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "last_version_number",
                table: "work",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Existing Works have never deleted a Version, so the highest issued number is their current one.
            migrationBuilder.Sql(
                "UPDATE work SET last_version_number = COALESCE((SELECT MAX(v.number) FROM work_version v WHERE v.work_id = work.id), 0);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "last_version_number",
                table: "work");
        }
    }
}
