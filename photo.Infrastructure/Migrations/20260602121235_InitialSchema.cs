using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace photo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "app_user",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    display_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    editing_software = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    account_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_app_user", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "photo_group",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    member_threshold = table.Column<int>(type: "integer", nullable: false, defaultValueSql: "15"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    status_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    dormant_since = table.Column<DateOnly>(type: "date", nullable: true),
                    archived_by = table.Column<Guid>(type: "uuid", nullable: true),
                    archived_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_photo_group", x => x.id);
                    table.ForeignKey(
                        name: "FK_photo_group_app_user_archived_by",
                        column: x => x.archived_by,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_photo_group_app_user_created_by",
                        column: x => x.created_by,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "taxonomy_node",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "text", nullable: false),
                    slug = table.Column<string>(type: "text", nullable: false),
                    path = table.Column<string>(type: "text", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taxonomy_node", x => x.id);
                    table.ForeignKey(
                        name: "FK_taxonomy_node_app_user_created_by",
                        column: x => x.created_by,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_taxonomy_node_taxonomy_node_parent_id",
                        column: x => x.parent_id,
                        principalTable: "taxonomy_node",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "group_taxonomy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    taxonomy_node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_group_taxonomy", x => x.id);
                    table.ForeignKey(
                        name: "FK_group_taxonomy_app_user_created_by",
                        column: x => x.created_by,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_group_taxonomy_photo_group_group_id",
                        column: x => x.group_id,
                        principalTable: "photo_group",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_group_taxonomy_taxonomy_node_taxonomy_node_id",
                        column: x => x.taxonomy_node_id,
                        principalTable: "taxonomy_node",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "taxonomy_reparent_proposal",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    current_parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proposed_parent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: true),
                    proposed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    proposed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    status_code = table.Column<string>(type: "character varying(21)", maxLength: 21, nullable: false),
                    reviewed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    review_notes = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taxonomy_reparent_proposal", x => x.id);
                    table.ForeignKey(
                        name: "FK_taxonomy_reparent_proposal_app_user_proposed_by",
                        column: x => x.proposed_by,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_taxonomy_reparent_proposal_app_user_reviewed_by",
                        column: x => x.reviewed_by,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_taxonomy_reparent_proposal_taxonomy_node_current_parent_id",
                        column: x => x.current_parent_id,
                        principalTable: "taxonomy_node",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_taxonomy_reparent_proposal_taxonomy_node_node_id",
                        column: x => x.node_id,
                        principalTable: "taxonomy_node",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_taxonomy_reparent_proposal_taxonomy_node_proposed_parent_id",
                        column: x => x.proposed_parent_id,
                        principalTable: "taxonomy_node",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_app_user_display_name",
                table: "app_user",
                column: "display_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_app_user_email",
                table: "app_user",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_group_taxonomy_created_by",
                table: "group_taxonomy",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_group_taxonomy_group_id",
                table: "group_taxonomy",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "IX_group_taxonomy_group_id_taxonomy_node_id",
                table: "group_taxonomy",
                columns: new[] { "group_id", "taxonomy_node_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_group_taxonomy_taxonomy_node_id",
                table: "group_taxonomy",
                column: "taxonomy_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_photo_group_archived_by",
                table: "photo_group",
                column: "archived_by");

            migrationBuilder.CreateIndex(
                name: "IX_photo_group_created_by",
                table: "photo_group",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_photo_group_status_code",
                table: "photo_group",
                column: "status_code");

            migrationBuilder.CreateIndex(
                name: "IX_taxonomy_node_created_by",
                table: "taxonomy_node",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_taxonomy_node_parent_id",
                table: "taxonomy_node",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "IX_taxonomy_node_path",
                table: "taxonomy_node",
                column: "path");

            migrationBuilder.CreateIndex(
                name: "IX_taxonomy_node_slug",
                table: "taxonomy_node",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_taxonomy_reparent_proposal_current_parent_id",
                table: "taxonomy_reparent_proposal",
                column: "current_parent_id");

            migrationBuilder.CreateIndex(
                name: "IX_taxonomy_reparent_proposal_node_id",
                table: "taxonomy_reparent_proposal",
                column: "node_id");

            migrationBuilder.CreateIndex(
                name: "IX_taxonomy_reparent_proposal_proposed_by",
                table: "taxonomy_reparent_proposal",
                column: "proposed_by");

            migrationBuilder.CreateIndex(
                name: "IX_taxonomy_reparent_proposal_proposed_parent_id",
                table: "taxonomy_reparent_proposal",
                column: "proposed_parent_id");

            migrationBuilder.CreateIndex(
                name: "IX_taxonomy_reparent_proposal_reviewed_by",
                table: "taxonomy_reparent_proposal",
                column: "reviewed_by");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "group_taxonomy");

            migrationBuilder.DropTable(
                name: "taxonomy_reparent_proposal");

            migrationBuilder.DropTable(
                name: "photo_group");

            migrationBuilder.DropTable(
                name: "taxonomy_node");

            migrationBuilder.DropTable(
                name: "app_user");
        }
    }
}
