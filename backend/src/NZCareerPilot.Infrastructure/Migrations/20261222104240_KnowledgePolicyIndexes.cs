using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NZCareerPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class KnowledgePolicyIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                create index job_owner_fk on careerpilot.indexing_jobs(id,owner_id);
                create index chunk_index_fk on careerpilot.resume_chunks(id,owner_id,provider,model,dimensions);
                """);
            SetPolicy(migrationBuilder, "(select nullif(current_setting('careerpilot.owner',true),'')::uuid)");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            SetPolicy(migrationBuilder, "nullif(current_setting('careerpilot.owner',true),'')::uuid");
            migrationBuilder.Sql("drop index careerpilot.job_owner_fk, careerpilot.chunk_index_fk");
        }

        private static void SetPolicy(MigrationBuilder migrationBuilder, string owner)
        {
            foreach (var table in new[] { "resume_indexes", "indexing_jobs", "resume_embeddings", "resume_chunks" })
                migrationBuilder.Sql($"""
                    alter policy rag_owner on careerpilot.{table}
                    using(owner_id={owner}) with check(owner_id={owner});
                    """);
        }
    }
}
