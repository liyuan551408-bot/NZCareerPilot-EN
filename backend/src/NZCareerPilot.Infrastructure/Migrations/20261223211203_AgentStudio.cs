using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NZCareerPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AgentStudio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                create table careerpilot.agent_memories(
                  id uuid primary key default gen_random_uuid(),
                  owner_id uuid not null references auth.users(id) on delete cascade,
                  note text not null check(length(note) between 1 and 500),
                  provider text not null, model text not null, dimensions int not null,
                  embedding extensions.vector not null check(extensions.vector_dims(embedding)=dimensions),
                  created_at timestamptz not null default now(),
                  unique(owner_id,provider,model,dimensions,note));
                create table careerpilot.agent_runs(
                  id uuid primary key default gen_random_uuid(),
                  owner_id uuid not null references auth.users(id) on delete cascade,
                  state text not null default 'Queued',
                  payload jsonb not null, revision int not null default 0,
                  attempts int not null default 0, lease uuid, due timestamptz not null default now(),
                  updated_at timestamptz not null default now());
                create index agent_runs_owner on careerpilot.agent_runs(owner_id,updated_at desc);
                create index agent_runs_queue on careerpilot.agent_runs(due) where state in ('Queued','Running');
                """);
            foreach (var table in new[] { "agent_memories", "agent_runs" })
                migrationBuilder.Sql($"""
                    revoke all on careerpilot.{table} from public,anon,authenticated;
                    alter table careerpilot.{table} enable row level security;
                    grant select,insert,update,delete on careerpilot.{table} to careerpilot_rag;
                    create policy studio_owner on careerpilot.{table} to careerpilot_rag
                      using(owner_id=nullif((select current_setting('careerpilot.owner',true)),'')::uuid)
                      with check(owner_id=nullif((select current_setting('careerpilot.owner',true)),'')::uuid);
                    """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop table careerpilot.agent_runs,careerpilot.agent_memories");
        }
    }
}
