using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NZCareerPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ResumeKnowledge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                create extension if not exists vector with schema extensions;
                create role careerpilot_rag nologin nobypassrls;
                grant careerpilot_rag to postgres;
                grant usage on schema careerpilot, extensions to careerpilot_rag;
                alter table careerpilot.resumes add unique(id,owner_id);
                alter table careerpilot.resume_versions add unique(id,resume_id);

                create table careerpilot.resume_indexes (
                  id uuid primary key, owner_id uuid not null, resume_id uuid not null, version_id uuid not null,
                  source_hash text not null, provider text not null, model text not null, dimensions int not null,
                  created_at timestamptz not null default now(), active boolean not null default false,
                  unique(id,owner_id), unique(id,owner_id,provider,model,dimensions),
                  foreign key(resume_id,owner_id) references careerpilot.resumes(id,owner_id) on delete cascade,
                  foreign key(version_id,resume_id) references careerpilot.resume_versions(id,resume_id) on delete cascade
                );
                create unique index one_live_index on careerpilot.resume_indexes(version_id) where active;
                create index by_version on careerpilot.resume_indexes(owner_id,version_id);
                create index knowledge_resume on careerpilot.resume_indexes(resume_id,owner_id);
                create index knowledge_version on careerpilot.resume_indexes(version_id,resume_id);

                create table careerpilot.indexing_jobs (
                  id uuid primary key, owner_id uuid not null,
                  status text not null check(status in ('Queued','Building','Ready','Failed','Cancelled')),
                  attempts int not null default 0, due timestamptz not null default now(), lease uuid,
                  foreign key(id,owner_id) references careerpilot.resume_indexes(id,owner_id) on delete cascade
                );
                create index pending_jobs on careerpilot.indexing_jobs(due) where status in ('Queued','Building');

                create table careerpilot.resume_embeddings (
                  owner_id uuid not null, provider text not null, model text not null, dimensions int not null,
                  digest text not null, embedding extensions.vector,
                  primary key(owner_id,provider,model,dimensions,digest),
                  check(extensions.vector_dims(embedding)=dimensions)
                );
                create table careerpilot.resume_chunks (
                  id uuid not null, owner_id uuid not null, seq int not null, section text not null,
                  source text not null, line int not null, start_pos int not null, body text not null,
                  provider text not null, model text not null, dimensions int not null, digest text not null,
                  primary key(id,seq),
                  foreign key(id,owner_id,provider,model,dimensions)
                    references careerpilot.resume_indexes(id,owner_id,provider,model,dimensions) on delete cascade,
                  foreign key(owner_id,provider,model,dimensions,digest)
                    references careerpilot.resume_embeddings
                );
                create index chunk_embedding on careerpilot.resume_chunks(owner_id,provider,model,dimensions,digest);

                create function careerpilot.forget_chunk() returns trigger language plpgsql set search_path='' as $$
                begin
                  delete from careerpilot.resume_embeddings e
                  where (e.owner_id,e.provider,e.model,e.dimensions,e.digest)=
                        (old.owner_id,old.provider,old.model,old.dimensions,old.digest)
                    and not exists(select from careerpilot.resume_chunks c
                      where (c.owner_id,c.provider,c.model,c.dimensions,c.digest)=
                            (old.owner_id,old.provider,old.model,old.dimensions,old.digest));
                  return null;
                end $$;
                create trigger forget_chunk after delete on careerpilot.resume_chunks
                  for each row execute function careerpilot.forget_chunk();

                create function careerpilot.invalidate_knowledge() returns trigger language plpgsql set search_path='' as $$
                begin
                  delete from careerpilot.resume_indexes where version_id=old.id;
                  return null;
                end $$;
                create trigger invalidate_knowledge after update on careerpilot.resume_versions
                  for each row when ((old.original_text,old.education,old.experience,old.projects,old.skills,old.reviewed_at is null)
                    is distinct from (new.original_text,new.education,new.experience,new.projects,new.skills,new.reviewed_at is null))
                  execute function careerpilot.invalidate_knowledge();
                """);
            foreach (var table in new[] { "resume_indexes", "indexing_jobs", "resume_embeddings", "resume_chunks" })
                migrationBuilder.Sql($"""
                    revoke all on careerpilot.{table} from public, anon, authenticated;
                    alter table careerpilot.{table} enable row level security;
                    grant select,insert,update,delete on careerpilot.{table} to careerpilot_rag;
                    create policy rag_owner on careerpilot.{table} to careerpilot_rag
                      using(owner_id=nullif(current_setting('careerpilot.owner',true),'')::uuid)
                      with check(owner_id=nullif(current_setting('careerpilot.owner',true),'')::uuid);
                    """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                drop trigger invalidate_knowledge on careerpilot.resume_versions;
                drop table careerpilot.resume_chunks, careerpilot.indexing_jobs, careerpilot.resume_embeddings, careerpilot.resume_indexes;
                drop function careerpilot.forget_chunk(), careerpilot.invalidate_knowledge();
                alter table careerpilot.resumes drop constraint resumes_id_owner_id_key;
                alter table careerpilot.resume_versions drop constraint resume_versions_id_resume_id_key;
                revoke usage on schema careerpilot,extensions from careerpilot_rag;
                drop role careerpilot_rag;
                """);
        }
    }
}
