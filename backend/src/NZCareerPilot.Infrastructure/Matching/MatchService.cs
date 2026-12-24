using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Matching;
using NZCareerPilot.Application.Resumes;
using NZCareerPilot.Infrastructure.Knowledge;

namespace NZCareerPilot.Infrastructure.Matching;

public sealed partial class MatchService(ICurrentUser user, JobService jobs, IResumeLibrary library, KnowledgeStore kb,
    KnowledgeAi client, MatchAi ai, Scoring scoring) : IJobAnalysisService, IResumeMatchingService, IJobRecommendationService, ICoverLetterService
{
    private Guid Owner => user.Id ?? throw new KnowledgeException(401, "Sign in first.");
    private static KnowledgeException Missing() => new(404, "Job, CV or report not found.");
    private static KnowledgeException Changed() => new(409, "The job, CV, eligibility details or provider changed. Review and confirm again.");
    private static string Json<T>(T value) => JsonSerializer.Serialize(value);
    private static T Read<T>(NpgsqlDataReader r, int i) => JsonSerializer.Deserialize<T>(r.GetString(i))!;
    private Task<T> Scope<T>(CancellationToken ct, Func<Task<T>> run) => kb.Scoped(Owner, ct, run);
    private Models Config => client.Models;

    public Task<Rights> Profile(CancellationToken ct) => Scope(ct, async () =>
        (await kb.Rows(ct, "select rights,sponsorship,limited_hours,updated_at from work_eligibility_profiles where owner_id=$1",
            r => new Rights(r.IsDBNull(0) ? null : r.GetBoolean(0), r.IsDBNull(1) ? null : r.GetBoolean(1),
                r.IsDBNull(2) ? null : r.GetBoolean(2), r.GetFieldValue<DateTimeOffset>(3)), Owner)).SingleOrDefault() ?? new Rights());

    public async Task<Rights> UpdateProfile(Rights input, CancellationToken ct)
    {
        await Scope(ct, () => kb.Execute(ct, """
            insert into work_eligibility_profiles as w(owner_id,rights,sponsorship,limited_hours)
            values($1,$2::boolean,$3::boolean,$4::boolean)
            on conflict(owner_id) do update set rights=excluded.rights,sponsorship=excluded.sponsorship,
              limited_hours=excluded.limited_hours,updated_at=clock_timestamp()
            where (w.rights,w.sponsorship,w.limited_hours) is distinct from (excluded.rights,excluded.sponsorship,excluded.limited_hours)
            """, Owner, (object?)input.RightsToWork ?? DBNull.Value, (object?)input.Sponsorship ?? DBNull.Value, (object?)input.LimitedHours ?? DBNull.Value));
        return await Profile(ct);
    }

    private static string Hash(JobResponse j) => Chunker.Hash(Json(new { j.Id, j.Title, j.Company, j.Location, j.Description, j.SalaryMin, j.SalaryMax }));
    public async Task<JobPreview> PreviewJob(Guid job, CancellationToken ct)
    {
        var j = await jobs.Get(job, ct) ?? throw Missing();
        return new(j, new(false, Guid.Empty, Guid.Empty, "job-only", Hash(j), "job-only",
            Config.Provider, Config.Model, Config.GenerationModel, Config.Dimensions));
    }
    public sealed record JobPreview(JobResponse Job, Consent Authorization);

    private void Require(Consent a)
    {
        if (!a.ConsentGiven || a.LetterFor != null) throw new KnowledgeException(400, "Confirm sharing with the selected provider.");
        if (!Config.Available) throw new KnowledgeException(503, "AI is not configured.");
        if (a.Provider != Config.Provider || a.Model != Config.Model || a.GenerationModel != Config.GenerationModel || a.Dimensions != Config.Dimensions) throw Changed();
    }

    public async Task<PreviewData> Preview(Guid job, Guid version, CancellationToken ct)
    {
        var j = await jobs.Get(job, ct) ?? throw Missing();
        var cv = await library.Get(version, ct) ?? throw Missing();
        var index = (await kb.State(version, ct)).ActiveId ?? throw new KnowledgeException(409, "Build a compatible knowledge base for this CV first.");
        var source = Chunker.Split(cv);
        var p = await Profile(ct);
        return new(new(false, version, index, source.SourceHash, Hash(j), Chunker.Hash(Json(p)), Config.Provider, Config.Model, Config.GenerationModel,
            Config.Dimensions), j, cv.Number, source.Chunks.ToList());
    }

    private async Task<PreviewData> Validate(Guid job, Consent a, CancellationToken ct)
    {
        Require(a);
        var preview = await Preview(job, a.VersionId, ct);
        if ((preview.Authorization with { ConsentGiven = true }) != a) throw Changed();
        return preview;
    }

    private const string ParserVersion = "1.1";
    private Task<List<(Guid Id, Analysis Value)>> Cached(Guid job, string hash, CancellationToken ct) => Scope(ct, () =>
        kb.Rows(ct, """
            select id,requirements from job_analyses where job_id=$1 and owner_id=$2 and source_hash=$3
            and provider=$4 and model=$5 and parser_version=$6
            """, r => (r.GetGuid(0), Read<Analysis>(r, 1)), job, Owner, hash, Config.Provider, Config.GenerationModel, ParserVersion));

    public async Task<Analysis?> Existing(Guid job, CancellationToken ct)
    {
        var j = await jobs.Get(job, ct) ?? throw Missing();
        return (await Cached(job, Hash(j), ct)).SingleOrDefault().Value;
    }

    public async Task<Analysis> AnalyzeJob(Guid job, Consent approval, CancellationToken ct)
    {
        Require(approval);
        var j = await jobs.Get(job, ct) ?? throw Missing();
        if (approval.JobHash != Hash(j)) throw Changed();
        return (await Parse(j, ct)).Value;
    }

    private async Task<(Guid Id, Analysis Value)> Parse(JobResponse j, CancellationToken ct)
    {
        var hash = Hash(j);
        var cached = await Cached(j.Id, hash, ct);
        if (cached.Count > 0) return cached.Single();
        var parsed = await ai.Parse(j, ct);
        await Scope(ct, () => kb.Execute(ct, """
            insert into job_analyses(id,owner_id,job_id,source_hash,provider,model,parser_version,requirements)
            values(gen_random_uuid(),$1,$2,$3,$4,$5,$6,$7::jsonb) on conflict do nothing
            """, Owner, j.Id, hash, Config.Provider, Config.GenerationModel, ParserVersion, Json(parsed)));
        return (await Cached(j.Id, hash, ct)).Single();
    }

    public async Task<Guid> MatchResume(Guid job, Consent approval, CancellationToken ct)
    {
        var preview = await Validate(job, approval, ct);
        var cv = await library.Get(approval.VersionId, ct) ?? throw Missing();
        return await Scope(ct, async () =>
        {
            var id = Guid.NewGuid();
            var n = await kb.Execute(ct, """
                insert into match_reports(id,owner_id,job_id,resume_id,version_id,index_id,consent,title,cv_version,status)
                select $1,$2,$3,$4,$5,$6,$7::jsonb,$8,$9,'Queued'
                where exists(select from resume_indexes where id=$6 and version_id=$5 and active and source_hash=$10)
                on conflict do nothing
                """, id, Owner, job, cv.ResumeId, cv.Id, approval.IndexId, Json(approval), preview.Job.Title, cv.Number, approval.SourceHash);
            if (n == 1) return id;
            var same = await kb.Rows(ct, """
                select id from match_reports where job_id=$1 and version_id=$2 and consent=$3::jsonb
                and status in ('Queued','Parsing','Retrieving','Evaluating','Scoring')
                """, r => r.GetGuid(0), job, cv.Id, Json(approval));
            return same.Count == 1 ? same.Single() : throw Changed();
        });
    }

    public Task<Report> Get(Guid id, CancellationToken ct) => Scope(ct, async () =>
        (await kb.Rows(ct, """
            select id,job_id,title,cv_version,status,created_at,finished_at,consent,error,result from match_reports where id=$1 and owner_id=$2
            """, r => new Report(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetInt32(3), r.GetString(4), r.GetFieldValue<DateTimeOffset>(5),
                r.IsDBNull(6) ? null : r.GetFieldValue<DateTimeOffset>(6), Read<Consent>(r, 7), r.IsDBNull(8) ? null : r.GetString(8),
                r.IsDBNull(9) ? null : Read<Result>(r, 9)), id, Owner)).SingleOrDefault() ?? throw Missing());

    public Task<List<Summary>> History(Guid? job, Guid? version, CancellationToken ct) => Scope(ct, () =>
        kb.Rows(ct, """
            select id,job_id,title,cv_version,status,created_at,(result->>'Score')::numeric,result->'Advice'->>'Recommendation'
            from match_reports where owner_id=$1 and ($2::uuid is null or job_id=$2) and ($3::uuid is null or version_id=$3)
            order by created_at desc
            """, r => new Summary(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetInt32(3), r.GetString(4),
                r.GetFieldValue<DateTimeOffset>(5), r.IsDBNull(6) ? null : r.GetDecimal(6), r.IsDBNull(7) ? null : r.GetString(7)),
            Owner, (object?)job ?? DBNull.Value, (object?)version ?? DBNull.Value));

    public async Task<List<Summary>> RecommendJobs(Guid? version, CancellationToken ct) =>
        (await History(null, version, ct)).Where(x => x.Status == "Completed").DistinctBy(x => x.JobId)
            .Where(x => x.Score != null && x.Recommendation is not ("Requirement not met" or "Verify eligibility" or "Verify requirements"))
            .OrderByDescending(x => x.Score).Take(10).ToList();

    public Task<int> Remove(Guid id, CancellationToken ct) => Scope(ct, () => kb.Execute(ct,
        "delete from match_reports where id=$1 and owner_id=$2", id, Owner));
    public Task<int> Cancel(Guid id, CancellationToken ct) => Scope(ct, () => kb.Execute(ct, """
        update match_reports set status='Cancelled',lease=null,finished_at=now()
        where id=$1 and owner_id=$2 and status in ('Queued','Parsing','Retrieving','Evaluating','Scoring')
        """, id, Owner));

    public Task<List<Letter>> Letters(Guid report, CancellationToken ct) => Scope(ct, () => kb.Rows(ct,
        "select id,content,citations,updated_at from cover_letters where report_id=$1 and owner_id=$2 order by updated_at desc",
        r => new Letter(r.GetGuid(0), r.GetString(1), Read<int[]>(r, 2), r.GetFieldValue<DateTimeOffset>(3)), report, Owner));

    public async Task<Letter> GenerateCoverLetter(Guid report, Consent approval, CancellationToken ct)
    {
        if (approval.LetterFor != report) throw new KnowledgeException(400, "Confirm this draft separately.");
        approval = approval with { LetterFor = null };
        Require(approval);
        var saved = await Get(report, ct);
        if (saved.Status != "Completed" || saved.Result == null || approval != saved.Authorization) throw Changed();
        var current = await Preview(saved.JobId, approval.VersionId, ct);
        if ((current.Authorization with { ConsentGiven = true, IndexId = approval.IndexId }) != approval) throw Changed();
        var draft = await ai.Draft(saved.Result, ct);
        var id = Guid.NewGuid();
        var n = await Scope(ct, () => kb.Execute(ct, """
            insert into cover_letters(id,report_id,owner_id,content,citations,provider,model)
            select $1,id,owner_id,$3,$4::jsonb,$5,$6 from match_reports where id=$2 and status='Completed'
            """, id, report, draft.Content, Json(draft.Citations), approval.Provider, approval.GenerationModel));
        if (n == 0) throw Changed();
        return (await Letters(report, ct)).Single(x => x.Id == id);
    }
    public Task<int> Edit(Guid id, EditLetter edit, CancellationToken ct) => Scope(ct, () => kb.Execute(ct,
        "update cover_letters set content=$1,updated_at=clock_timestamp() where id=$2 and owner_id=$3", edit.Content, id, Owner));
    public Task<int> DeleteLetter(Guid id, CancellationToken ct) => Scope(ct, () => kb.Execute(ct,
        "delete from cover_letters where id=$1 and owner_id=$2", id, Owner));
}
