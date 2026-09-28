using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace photo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCritiques : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "critique",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    critic_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    submitted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_critique", x => x.id);
                    table.ForeignKey(
                        name: "FK_critique_app_user_critic_id",
                        column: x => x.critic_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_critique_post_post_id",
                        column: x => x.post_id,
                        principalTable: "post",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "critique_criterion",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_critique_criterion", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "critique_score",
                columns: table => new
                {
                    criterion_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    critique_id = table.Column<Guid>(type: "uuid", nullable: false),
                    score = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_critique_score", x => new { x.critique_id, x.criterion_code });
                    table.CheckConstraint("ck_critique_score_range", "score BETWEEN 0 AND 10");
                    table.ForeignKey(
                        name: "FK_critique_score_critique_criterion_criterion_code",
                        column: x => x.criterion_code,
                        principalTable: "critique_criterion",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_critique_score_critique_critique_id",
                        column: x => x.critique_id,
                        principalTable: "critique",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "critique_criterion",
                columns: new[] { "code", "label", "sort_order", "type" },
                values: new object[,]
                {
                    { "composition", "Composition", 5, "subjective" },
                    { "depth_of_field", "Depth of Field", 3, "technical" },
                    { "exposure", "Exposure", 1, "technical" },
                    { "focus_sharpness", "Focus & Sharpness", 2, "technical" },
                    { "impact", "Impact", 6, "subjective" },
                    { "light", "Light", 7, "subjective" },
                    { "post_processing", "Post-processing", 4, "technical" },
                    { "storytelling_subject", "Storytelling / Subject", 8, "subjective" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_critique_critic_id",
                table: "critique",
                column: "critic_id");

            migrationBuilder.CreateIndex(
                name: "IX_critique_post_id_critic_id",
                table: "critique",
                columns: new[] { "post_id", "critic_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_critique_score_criterion_code",
                table: "critique_score",
                column: "criterion_code");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "critique_score");

            migrationBuilder.DropTable(
                name: "critique_criterion");

            migrationBuilder.DropTable(
                name: "critique");
        }
    }
}
