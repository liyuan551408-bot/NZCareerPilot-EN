using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NZCareerPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HiringPortals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "companies",
                schema: "careerpilot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    website = table.Column<string>(type: "text", nullable: false),
                    contact = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_companies", x => x.id);
                    table.ForeignKey("company_account", x=>x.owner_id, principalSchema:"auth", principalTable:"users", principalColumn:"id", onDelete:ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "moderation_log",
                schema: "careerpilot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor = table.Column<Guid>(type: "uuid", nullable: false),
                    subject = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_moderation_log", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "openings",
                schema: "careerpilot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    location = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    mode = table.Column<string>(type: "text", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_openings", x => x.id);
                    table.ForeignKey(
                        name: "FK_openings_companies_company_id",
                        column: x => x.company_id,
                        principalSchema: "careerpilot",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "submissions",
                schema: "careerpilot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    opening_id = table.Column<Guid>(type: "uuid", nullable: false),
                    applicant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    message = table.Column<string>(type: "text", nullable: false),
                    resume = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_submissions", x => x.id);
                    table.ForeignKey("candidate_account", x=>x.applicant_id, principalSchema:"auth", principalTable:"users", principalColumn:"id", onDelete:ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_submissions_openings_opening_id",
                        column: x => x.opening_id,
                        principalSchema: "careerpilot",
                        principalTable: "openings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_companies_owner_id",
                schema: "careerpilot",
                table: "companies",
                column: "owner_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_moderation_log_created",
                schema: "careerpilot",
                table: "moderation_log",
                column: "created");

            migrationBuilder.CreateIndex(
                name: "IX_openings_company_id",
                schema: "careerpilot",
                table: "openings",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "IX_openings_status_updated",
                schema: "careerpilot",
                table: "openings",
                columns: new[] { "status", "updated" });

            migrationBuilder.CreateIndex(
                name: "IX_submissions_applicant_id_opening_id",
                schema: "careerpilot",
                table: "submissions",
                columns: new[] { "applicant_id", "opening_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_submissions_opening_id",
                schema: "careerpilot",
                table: "submissions",
                column: "opening_id");
            foreach (var table in new[] { "companies", "openings", "submissions", "moderation_log" })
                migrationBuilder.Sql($"""
                    revoke all on careerpilot.{table} from public,anon,authenticated;
                    alter table careerpilot.{table} enable row level security;
                    """);
            migrationBuilder.Sql("""
                alter table careerpilot.companies add constraint company_state check (status in ('Pending','Approved','Declined','Suspended'));
                alter table careerpilot.openings add constraint opening_state check (status in ('Pending','Published','Declined','Closed'));
                alter table careerpilot.submissions add constraint candidate_stage check (status in ('Applied','Interview','Offer','Rejected','Withdrawn'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "moderation_log",
                schema: "careerpilot");

            migrationBuilder.DropTable(
                name: "submissions",
                schema: "careerpilot");

            migrationBuilder.DropTable(
                name: "openings",
                schema: "careerpilot");

            migrationBuilder.DropTable(
                name: "companies",
                schema: "careerpilot");
        }
    }
}
