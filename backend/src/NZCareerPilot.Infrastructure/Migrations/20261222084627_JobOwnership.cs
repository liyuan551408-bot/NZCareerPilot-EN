using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NZCareerPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class JobOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_jobs_created_at",
                schema: "careerpilot",
                table: "jobs");

            migrationBuilder.AddColumn<Guid>(
                name: "owner_id",
                schema: "careerpilot",
                table: "jobs",
                type: "uuid",
                nullable: false);

            migrationBuilder.Sql("""
                ALTER TABLE careerpilot.jobs ADD CONSTRAINT fk_jobs_owner
                FOREIGN KEY (owner_id) REFERENCES auth.users(id) ON DELETE CASCADE;
                CREATE POLICY jobs_owner ON careerpilot.jobs FOR ALL TO authenticated
                USING (owner_id = (select auth.uid())) WITH CHECK (owner_id = (select auth.uid()));
                """);

            migrationBuilder.CreateIndex(
                name: "IX_jobs_owner_id_created_at",
                schema: "careerpilot",
                table: "jobs",
                columns: new[] { "owner_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_jobs_owner_id_created_at",
                schema: "careerpilot",
                table: "jobs");

            migrationBuilder.Sql("DROP POLICY jobs_owner ON careerpilot.jobs;");
            migrationBuilder.DropColumn(
                name: "owner_id",
                schema: "careerpilot",
                table: "jobs");

            migrationBuilder.CreateIndex(
                name: "IX_jobs_created_at",
                schema: "careerpilot",
                table: "jobs",
                column: "created_at");
        }
    }
}

