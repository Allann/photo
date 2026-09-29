using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace photo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkShareKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "share_key",
                table: "work",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_owner_id_share_key",
                table: "work",
                columns: new[] { "owner_id", "share_key" },
                unique: true,
                filter: "share_key IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_work_owner_id_share_key",
                table: "work");

            migrationBuilder.DropColumn(
                name: "share_key",
                table: "work");
        }
    }
}
