using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NZCareerPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ResumeLibrary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "resumes",
                schema: "careerpilot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    latest_version = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resumes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "resume_versions",
                schema: "careerpilot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    resume_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    file_name = table.Column<string>(type: "text", nullable: false),
                    original_text = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    education = table.Column<string>(type: "text", nullable: false),
                    experience = table.Column<string>(type: "text", nullable: false),
                    projects = table.Column<string>(type: "text", nullable: false),
                    skills = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resume_versions", x => x.id);
                    table.ForeignKey(
                        name: "FK_resume_versions_resumes_resume_id",
                        column: x => x.resume_id,
                        principalSchema: "careerpilot",
                        principalTable: "resumes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                ALTER TABLE careerpilot.resumes ADD CONSTRAINT fk_resume_owner
                    FOREIGN KEY (owner_id) REFERENCES auth.users(id) ON DELETE CASCADE;
                REVOKE ALL ON careerpilot.resumes, careerpilot.resume_versions FROM PUBLIC, anon, authenticated;
                ALTER TABLE careerpilot.resumes ENABLE ROW LEVEL SECURITY;
                ALTER TABLE careerpilot.resume_versions ENABLE ROW LEVEL SECURITY;
                CREATE POLICY own_resumes ON careerpilot.resumes TO authenticated
                    USING (owner_id = (SELECT auth.uid()));
                CREATE POLICY own_resume_versions ON careerpilot.resume_versions TO authenticated
                    USING (EXISTS (SELECT 1 FROM careerpilot.resumes r WHERE r.id = resume_id AND r.owner_id = (SELECT auth.uid())));
                """);

            migrationBuilder.CreateIndex(
                name: "IX_resume_versions_resume_id_number",
                schema: "careerpilot",
                table: "resume_versions",
                columns: new[] { "resume_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_resumes_owner_id_updated_at",
                schema: "careerpilot",
                table: "resumes",
                columns: new[] { "owner_id", "updated_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "resume_versions",
                schema: "careerpilot");

            migrationBuilder.DropTable(
                name: "resumes",
                schema: "careerpilot");
        }
    }
}

