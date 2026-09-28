using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace photo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddShootInvites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "shoot_invite",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    host_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    shoot_date = table.Column<DateOnly>(type: "date", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shoot_invite", x => x.id);
                    table.ForeignKey(
                        name: "FK_shoot_invite_app_user_host_id",
                        column: x => x.host_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_shoot_invite_photo_group_group_id",
                        column: x => x.group_id,
                        principalTable: "photo_group",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "shoot_invite_response",
                columns: table => new
                {
                    shoot_invite_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    coming = table.Column<bool>(type: "boolean", nullable: false),
                    answered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shoot_invite_response", x => new { x.shoot_invite_id, x.member_id });
                    table.ForeignKey(
                        name: "FK_shoot_invite_response_app_user_member_id",
                        column: x => x.member_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_shoot_invite_response_shoot_invite_shoot_invite_id",
                        column: x => x.shoot_invite_id,
                        principalTable: "shoot_invite",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_shoot_invite_group_id_shoot_date",
                table: "shoot_invite",
                columns: new[] { "group_id", "shoot_date" });

            migrationBuilder.CreateIndex(
                name: "IX_shoot_invite_host_id",
                table: "shoot_invite",
                column: "host_id");

            migrationBuilder.CreateIndex(
                name: "IX_shoot_invite_response_member_id",
                table: "shoot_invite_response",
                column: "member_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "shoot_invite_response");

            migrationBuilder.DropTable(
                name: "shoot_invite");
        }
    }
}
