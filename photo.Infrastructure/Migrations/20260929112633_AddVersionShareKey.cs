using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace photo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddVersionShareKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "share_key",
                table: "work_version",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_version_work_id_share_key",
                table: "work_version",
                columns: new[] { "work_id", "share_key" },
                unique: true,
                filter: "share_key IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_work_version_work_id_share_key",
                table: "work_version");

            migrationBuilder.DropColumn(
                name: "share_key",
                table: "work_version");
        }
    }
}
