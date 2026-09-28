using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace photo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddVersionNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "version_note",
                table: "work_version",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "version_note",
                table: "work_version");
        }
    }
}
