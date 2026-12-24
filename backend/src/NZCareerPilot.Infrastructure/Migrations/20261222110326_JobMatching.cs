using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NZCareerPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class JobMatching : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                alter table careerpilot.jobs add constraint match_job_owner unique(id,owner_id);
                create table careerpilot.job_analyses(
                    id uuid primary key, owner_id uuid not null, job_id uuid not null,
                    source_hash text not null, provider text not null, model text not null,
                    parser_version text not null, requirements jsonb not null, created_at timestamptz not null default now(),
                    unique(id,owner_id,job_id), unique(job_id,owner_id,source_hash,provider,model,parser_version),
                    foreign key(job_id,owner_id) references careerpilot.jobs(id,owner_id) on delete cascade);
                create table careerpilot.work_eligibility_profiles(
                    owner_id uuid primary key references auth.users(id) on delete cascade,
                    rights boolean, sponsorship boolean, limited_hours boolean, updated_at timestamptz not null default now());
                create table careerpilot.match_reports(
                    id uuid primary key,owner_id uuid not null,job_id uuid not null,resume_id uuid not null,
                    version_id uuid not null,index_id uuid not null,analysis_id uuid,
                    consent jsonb not null, title text not null, cv_version int not null,
                    status text not null check(status in ('Queued','Parsing','Retrieving','Evaluating','Scoring','Completed','Failed','Cancelled','Outdated')),
                    created_at timestamptz not null default now(),finished_at timestamptz,
                    lease uuid,due timestamptz not null default now(), attempts int not null default 0,
                    result jsonb,error text, unique(id,owner_id),
                    foreign key(job_id,owner_id) references careerpilot.jobs(id,owner_id) on delete cascade,
                    foreign key(resume_id,owner_id) references careerpilot.resumes(id,owner_id) on delete cascade,
                    foreign key(version_id,resume_id) references careerpilot.resume_versions(id,resume_id) on delete cascade,
                    foreign key(analysis_id,owner_id,job_id) references careerpilot.job_analyses(id,owner_id,job_id) on delete cascade);
                create unique index match_running on careerpilot.match_reports(job_id,owner_id,version_id)
                    where status in ('Queued','Parsing','Retrieving','Evaluating','Scoring');
                create index match_history on careerpilot.match_reports(job_id,owner_id,created_at desc);
                create index match_by_cv on careerpilot.match_reports(resume_id,owner_id);
                create index match_by_version on careerpilot.match_reports(version_id,resume_id);
                create index match_analysis on careerpilot.match_reports(analysis_id,owner_id,job_id);
                create index match_queue on careerpilot.match_reports(due) where status in ('Queued','Parsing','Retrieving','Evaluating','Scoring');
                create table careerpilot.match_evidence(
                    report_id uuid not null,owner_id uuid not null,requirement int not null,details jsonb not null,
                    primary key(report_id,owner_id,requirement),
                    foreign key(report_id,owner_id) references careerpilot.match_reports(id,owner_id) on delete cascade);
                create table careerpilot.cover_letters(
                    id uuid primary key,report_id uuid not null,owner_id uuid not null,content text not null,
                    citations jsonb not null,provider text not null,model text not null,
                    created_at timestamptz not null default now(),updated_at timestamptz not null default now(),
                    foreign key(report_id,owner_id) references careerpilot.match_reports(id,owner_id) on delete cascade);
                create index letters_by_report on careerpilot.cover_letters(report_id,owner_id);

                create function careerpilot.expire_matches() returns trigger language plpgsql set search_path='' as $$
                begin
                  if tg_table_name='jobs' then
                    update careerpilot.match_reports set status='Outdated',lease=null
                     where job_id=new.id and status not in ('Cancelled','Failed','Outdated');
                  elsif tg_table_name='resume_versions' then
                    update careerpilot.match_reports set status='Outdated',lease=null
                     where version_id=new.id and status not in ('Cancelled','Failed','Outdated');
                  else
                    update careerpilot.match_reports set status='Outdated',lease=null
                     where owner_id=new.owner_id and status not in ('Cancelled','Failed','Outdated');
                  end if;
                  return null;
                end $$;
                create trigger job_expiry after update on careerpilot.jobs for each row
                    when (old.* is distinct from new.*) execute function careerpilot.expire_matches();
                create trigger cv_expiry after update on careerpilot.resume_versions for each row
                    when ((old.original_text,old.education,old.experience,old.projects,old.skills,old.reviewed_at is null)
                    is distinct from (new.original_text,new.education,new.experience,new.projects,new.skills,new.reviewed_at is null))
                    execute function careerpilot.expire_matches();
                create trigger rights_expiry after insert or update on careerpilot.work_eligibility_profiles
                    for each row execute function careerpilot.expire_matches();
                """);
            foreach(var table in new[]{"job_analyses","match_reports","match_evidence","cover_letters","work_eligibility_profiles"})
                migrationBuilder.Sql($"""
                    revoke all on careerpilot.{table} from public,anon,authenticated;
                    alter table careerpilot.{table} enable row level security;
                    grant select,insert,update,delete on careerpilot.{table} to careerpilot_rag;
                    create policy match_owner on careerpilot.{table} to careerpilot_rag
                      using(owner_id=nullif((select current_setting('careerpilot.owner',true)),'')::uuid)
                      with check(owner_id=nullif((select current_setting('careerpilot.owner',true)),'')::uuid);
                    """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                drop trigger job_expiry on careerpilot.jobs;
                drop trigger cv_expiry on careerpilot.resume_versions;
                drop table careerpilot.cover_letters,careerpilot.match_evidence,careerpilot.match_reports,
                    careerpilot.job_analyses,careerpilot.work_eligibility_profiles;
                drop function careerpilot.expire_matches();
                alter table careerpilot.jobs drop constraint match_job_owner;
                """);
        }
    }
}
