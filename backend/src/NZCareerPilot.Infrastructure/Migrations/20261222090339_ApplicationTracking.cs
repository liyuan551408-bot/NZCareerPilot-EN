using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NZCareerPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ApplicationTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "applications",
                schema: "careerpilot",
                columns: table => new
                {
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_applications", x => x.job_id);
                    table.ForeignKey(
                        name: "FK_applications_jobs_job_id",
                        column: x => x.job_id,
                        principalSchema: "careerpilot",
                        principalTable: "jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "activities",
                schema: "careerpilot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_activities", x => x.id);
                    table.ForeignKey(
                        name: "FK_activities_applications_job_id",
                        column: x => x.job_id,
                        principalSchema: "careerpilot",
                        principalTable: "applications",
                        principalColumn: "job_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                ALTER TABLE careerpilot.applications ENABLE ROW LEVEL SECURITY;
                ALTER TABLE careerpilot.activities ENABLE ROW LEVEL SECURITY;
                REVOKE ALL ON careerpilot.applications, careerpilot.activities FROM PUBLIC, anon, authenticated;
                CREATE POLICY own_applications ON careerpilot.applications TO authenticated
                    USING (EXISTS (SELECT 1 FROM careerpilot.jobs j WHERE j.id = job_id AND j.owner_id = (SELECT auth.uid())));
                CREATE POLICY own_activities ON careerpilot.activities TO authenticated
                    USING (EXISTS (SELECT 1 FROM careerpilot.jobs j WHERE j.id = job_id AND j.owner_id = (SELECT auth.uid())));
                INSERT INTO careerpilot.applications SELECT id, 'Saved', created_at FROM careerpilot.jobs;
                INSERT INTO careerpilot.activities (id, job_id, status, occurred_at)
                    SELECT gen_random_uuid(), id, 'Saved', created_at FROM careerpilot.jobs;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_activities_job_id_occurred_at",
                schema: "careerpilot",
                table: "activities",
                columns: new[] { "job_id", "occurred_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "activities",
                schema: "careerpilot");

            migrationBuilder.DropTable(
                name: "applications",
                schema: "careerpilot");
        }
    }
}

