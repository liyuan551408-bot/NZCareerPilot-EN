using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NZCareerPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "careerpilot");

            migrationBuilder.CreateTable(
                name: "jobs",
                schema: "careerpilot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    company = table.Column<string>(type: "text", nullable: false),
                    location = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    salary_min = table.Column<decimal>(type: "numeric", nullable: true),
                    salary_max = table.Column<decimal>(type: "numeric", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_jobs", x => x.id);
                    table.CheckConstraint("required_text", "btrim(title) <> '' AND btrim(company) <> '' AND btrim(location) <> '' AND btrim(description) <> ''");
                    table.CheckConstraint("valid_salary", "salary_min >= 0 AND salary_max >= 0 AND salary_min <= salary_max");
                });

            migrationBuilder.Sql("""
                REVOKE ALL ON SCHEMA careerpilot FROM PUBLIC, anon, authenticated;
                REVOKE ALL ON ALL TABLES IN SCHEMA careerpilot FROM PUBLIC, anon, authenticated;
                ALTER TABLE careerpilot.jobs ENABLE ROW LEVEL SECURITY;
                ALTER TABLE careerpilot."__EFMigrationsHistory" ENABLE ROW LEVEL SECURITY;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_jobs_created_at",
                schema: "careerpilot",
                table: "jobs",
                column: "created_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "jobs",
                schema: "careerpilot");
        }
    }
}

