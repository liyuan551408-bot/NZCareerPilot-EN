using Microsoft.EntityFrameworkCore;
using Npgsql;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Matching;
using NZCareerPilot.Infrastructure.Knowledge;

namespace NZCareerPilot.Infrastructure.Matching;

public sealed record Assignment(Guid Id, Guid Owner, Guid Token, int Attempts);

public sealed partial class MatchService
{
    public static async Task<Assignment?> Claim(CareerDbContext db, CancellationToken ct, Guid? only = null)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var cmd = new NpgsqlCommand("""
                update careerpilot.match_reports set status='Parsing',lease=gen_random_uuid(),attempts=attempts+1,
                  due=now()+interval '10 minutes'
                where id=(select id from careerpilot.match_reports
                  where status in ('Queued','Parsing','Retrieving','Evaluating','Scoring') and due<=now()
                    and ($1::uuid is null or id=$1)
                  order by due limit 1 for update skip locked)
                returning id,owner_id,lease,attempts
                """, (NpgsqlConnection)db.Database.GetDbConnection());
            cmd.Parameters.Add(new NpgsqlParameter { Value = (object?)only ?? DBNull.Value });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            return await r.ReadAsync(ct) ? new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetInt32(3)) : null;
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    public async Task Run(Assignment lease, CancellationToken ct)
    {
        if (lease.Owner != Owner) throw Missing();
        var id = lease.Id;
        async Task Stage(string status)
        {
            var n = await Scope(ct, () => kb.Execute(ct, "update match_reports set status=$1,due=now()+interval '10 minutes' where id=$2 and lease=$3",
                status, id, lease.Token));
            if (n != 1) throw Changed();
        }
        try
        {
            if (lease.Attempts > 3) throw new KnowledgeException(503, "Analysis interrupted. Please retry.");
            var record = await Get(id, ct);
            var a = record.Authorization;
            var preview = await Validate(record.JobId, a, ct);
            await Stage("Parsing");
            var parsed = await Parse(preview.Job, ct);
            await Stage("Retrieving");
            var queries = parsed.Value.Requirements.Where(r => r.Kind is not ("Job Type" or "Work Eligibility"))
                .GroupBy(r => r.Kind).Select(g => g.Key + ": " + string.Join(", ", g.OrderByDescending(r => r.Required).Select(r => r.Term)));
            List<Hit> candidates = [];
            foreach (var query in queries)
            {
                var permission = new Permission(true, a.Provider, a.Model, a.Dimensions, a.SourceHash, a.GenerationModel,
                    a.IndexId, Question: query[..Math.Min(query.Length, 500)], TopK: 8);
                candidates.AddRange(await kb.SearchResumeKnowledge(a.VersionId, permission, ct));
            }
            var skills = parsed.Value.Requirements.Where(r => r.Kind == "Technical Skills").ToList();
            var hits = candidates.OrderByDescending(h => h.Score).DistinctBy(h => h.Chunk.Sequence)
                .OrderByDescending(h => skills.Count(r => Scoring.Mentions(h.Chunk.Text, r.Term)))
                .Take(12).ToList();
            await Stage("Evaluating");
            var rights = await Profile(ct);
            if (Chunker.Hash(Json(rights)) != a.ProfileHash) throw Changed();
            var rows = await ai.Evaluate(parsed.Value, hits, rights, ct);
            await Stage("Scoring");
            var result = scoring.Evaluate(parsed.Value, rows);
            await Validate(record.JobId, a, ct);
            await Scope(ct, async () =>
            {
                var n = await kb.Execute(ct, """
                    update match_reports set result=$1::jsonb,analysis_id=$2,status='Completed',lease=null,error=null,finished_at=clock_timestamp()
                    where id=$3 and lease=$4
                    """, Json(result), parsed.Id, id, lease.Token);
                if (n != 1) throw Changed();
                return await kb.Execute(ct, """
                    insert into match_evidence(report_id,owner_id,requirement,details)
                    select $1,$2,(item->>'Requirement')::int,item from jsonb_array_elements($3::jsonb) item
                    """, id, Owner, Json(rows));
            });
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            var known = ex as KnowledgeException;
            var status = known?.Status == 409 ? "Outdated" : known?.Transient == true && lease.Attempts < 3 ? "Queued" : "Failed";
            await Scope(ct, () => kb.Execute(ct, """
                update match_reports set status=$1,lease=null,error=$2,due=now()+interval '10 seconds'*attempts
                where id=$3 and lease=$4
                """, status, known?.Message ?? "Analysis could not finish. Retry later.", id, lease.Token));
        }
    }
}
