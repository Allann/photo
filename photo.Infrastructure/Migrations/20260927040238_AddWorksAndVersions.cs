using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace photo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWorksAndVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "work",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shooting_context = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work", x => x.id);
                    table.ForeignKey(
                        name: "FK_work_app_user_owner_id",
                        column: x => x.owner_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "work_version",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    master_blob_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    thumbnail_blob_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    exif_aperture = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    exif_date_shot = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    exif_focal_length = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    exif_iso = table.Column<int>(type: "integer", nullable: true),
                    exif_make = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    exif_model = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    exif_shutter_speed = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_version", x => x.id);
                    table.ForeignKey(
                        name: "FK_work_version_work_work_id",
                        column: x => x.work_id,
                        principalTable: "work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_work_owner_id",
                table: "work",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "IX_work_version_master_blob_id",
                table: "work_version",
                column: "master_blob_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_version_thumbnail_blob_id",
                table: "work_version",
                column: "thumbnail_blob_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_version_work_id_number",
                table: "work_version",
                columns: new[] { "work_id", "number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "work_version");

            migrationBuilder.DropTable(
                name: "work");
        }
    }
}
