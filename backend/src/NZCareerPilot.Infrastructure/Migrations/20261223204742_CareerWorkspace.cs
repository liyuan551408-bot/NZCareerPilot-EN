using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NZCareerPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CareerWorkspace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "source_url",
                schema: "careerpilot",
                table: "jobs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "plan",
                schema: "careerpilot",
                table: "applications",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "practice_sessions",
                schema: "careerpilot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    rounds = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_practice_sessions", x => x.id);
                    table.ForeignKey(
                        name: "FK_practice_sessions_jobs_job_id",
                        column: x => x.job_id,
                        principalSchema: "careerpilot",
                        principalTable: "jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "search_profiles",
                schema: "careerpilot",
                columns: table => new
                {
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    settings = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_search_profiles", x => x.owner_id);
                    table.ForeignKey("profiles_owner",x=>x.owner_id,principalTable:"users",principalColumn:"id",principalSchema:"auth",onDelete:ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_jobs_owner_id_source_url",
                schema: "careerpilot",
                table: "jobs",
                columns: new[] { "owner_id", "source_url" },
                unique: true,
                filter: "source_url is not null");
            migrationBuilder.Sql("""
                alter table careerpilot.search_profiles enable row level security;
                alter table careerpilot.practice_sessions enable row level security;
                revoke all on careerpilot.search_profiles, careerpilot.practice_sessions from public,anon,authenticated;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_practice_sessions_job_id",
                schema: "careerpilot",
                table: "practice_sessions",
                column: "job_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "practice_sessions",
                schema: "careerpilot");

            migrationBuilder.DropTable(
                name: "search_profiles",
                schema: "careerpilot");

            migrationBuilder.DropIndex(
                name: "IX_jobs_owner_id_source_url",
                schema: "careerpilot",
                table: "jobs");

            migrationBuilder.DropColumn(
                name: "source_url",
                schema: "careerpilot",
                table: "jobs");

            migrationBuilder.DropColumn(
                name: "plan",
                schema: "careerpilot",
                table: "applications");
        }
    }
}

