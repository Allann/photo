using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace photo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountDeletionAndExport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_app_user_display_name",
                table: "app_user");

            migrationBuilder.CreateTable(
                name: "data_export",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    blob_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_data_export", x => x.id);
                    table.ForeignKey(
                        name: "FK_data_export_app_user_member_id",
                        column: x => x.member_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_app_user_display_name",
                table: "app_user",
                column: "display_name",
                unique: true,
                filter: "account_status <> 'Deleted'");

            migrationBuilder.CreateIndex(
                name: "IX_data_export_member_id",
                table: "data_export",
                column: "member_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "data_export");

            migrationBuilder.DropIndex(
                name: "ix_app_user_display_name",
                table: "app_user");

            migrationBuilder.CreateIndex(
                name: "ix_app_user_display_name",
                table: "app_user",
                column: "display_name",
                unique: true);
        }
    }
}
