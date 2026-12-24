using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NZCareerPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CareerAgent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                create table careerpilot.agent_threads(
                  id uuid primary key,owner_id uuid not null references auth.users(id) on delete cascade,
                  title text not null, provider text not null,model text not null,
                  updated_at timestamptz not null default now(),revision int not null default 0,
                  unique(id,owner_id));
                create index agent_recent on careerpilot.agent_threads(owner_id,updated_at desc);
                create table careerpilot.agent_turns(
                  thread_id uuid not null,owner_id uuid not null,ordinal int not null,
                  content text not null,reply text not null,actions jsonb not null,created_at timestamptz not null default now(),
                  primary key(thread_id,owner_id,ordinal),
                  foreign key(thread_id,owner_id) references careerpilot.agent_threads(id,owner_id) on delete cascade);
                """);
            foreach (var table in new[] { "agent_threads", "agent_turns" })
                migrationBuilder.Sql($"""
                    revoke all on careerpilot.{table} from public,anon,authenticated;
                    alter table careerpilot.{table} enable row level security;
                    grant select,insert,update,delete on careerpilot.{table} to careerpilot_rag;
                    create policy agent_owner on careerpilot.{table} to careerpilot_rag
                      using(owner_id=nullif((select current_setting('careerpilot.owner',true)),'')::uuid)
                      with check(owner_id=nullif((select current_setting('careerpilot.owner',true)),'')::uuid);
                    """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop table careerpilot.agent_turns,careerpilot.agent_threads");
        }
    }
}
