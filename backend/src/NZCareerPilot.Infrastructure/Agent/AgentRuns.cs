using Microsoft.EntityFrameworkCore;
using Npgsql;
using NZCareerPilot.Application.Agent;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Resumes;
using NZCareerPilot.Infrastructure.Career;
using NZCareerPilot.Infrastructure.Knowledge;
using NZCareerPilot.Infrastructure.Matching;
using System.Text.Json;

namespace NZCareerPilot.Infrastructure.Agent;

public sealed class AgentRuns(ICurrentUser user, KnowledgeStore store, KnowledgeAi ai, AgentMemory memory,
    JobService jobs, IResumeLibrary library, MatchService matches, DiscoveryService discover)
{
    private Guid Owner => user.Id ?? throw new KnowledgeException(401, "Sign in first.");
    private static KnowledgeException Conflict() => new(409, "Run or model changed. Refresh and review the task.");
    private static KnowledgeException Missing() => new(404, "Run or selection unavailable.");
    private const string Fields = "id,state,revision,updated_at,payload";
    private static AgentRun Read(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetInt32(2), r.GetFieldValue<DateTimeOffset>(3),
        JsonSerializer.Deserialize<Progress>(r.GetString(4))!);
    public Task<List<AgentRun>> List(CancellationToken ct) => store.Scoped(Owner, ct, () => store.Rows(ct,
        "select " + Fields + " from agent_runs where owner_id=$1 order by updated_at desc", Read, Owner));
    private async Task<AgentRun> Get(Guid id, CancellationToken ct) => (await store.Scoped(Owner, ct, () => store.Rows(ct,
        "select " + Fields + " from agent_runs where id=$1 and owner_id=$2", Read, id, Owner))).SingleOrDefault() ?? throw Missing();
    private async Task<string[]> Check(Mission input, CancellationToken ct)
    {
        if (input.Cycles is < 1 or > 7 || !input.Consent || string.IsNullOrWhiteSpace(input.Goal) || input.Goal.Length > 1200) throw new KnowledgeException(400, "Confirm your goal and provider.");
        if (!ai.Models.Available || input.Provider != ai.Models.Provider || input.Model != ai.Models.GenerationModel) throw Conflict();
        if (input.JobId is Guid j && await jobs.Get(j, ct) == null) throw Missing();
        if (input.VersionId is Guid v && await library.Get(v, ct) == null) throw Missing();
        return await memory.Resolve(input.MemoryIds, ct);
    }
    public async Task<AgentRun> Start(Mission input, CancellationToken ct)
    {
        await Check(input, ct);
        var progress = new Progress(input, [], [], []);
        return await store.Scoped(Owner, ct, async () =>
        {
            await store.Execute(ct, "select pg_advisory_xact_lock(hashtextextended($1,0))", Owner.ToString());
            return (await store.Rows(ct, """
                insert into agent_runs(owner_id,payload)
                select $1,$2::jsonb where (select count(*) from agent_runs where owner_id=$1 and state in ('Running','Queued','Waiting'))<5
                returning id,state,revision,updated_at,payload
                """, Read, Owner, JsonSerializer.Serialize(progress))).SingleOrDefault() ?? throw new KnowledgeException(409, "Finish or cancel an open run first.");
        });
    }
    public async Task<bool> Remove(Guid id, CancellationToken ct) => await store.Scoped(Owner, ct, () => store.Execute(ct,
        "delete from agent_runs where id=$1 and owner_id=$2 and state in ('Completed','Partial','Cancelled','Failed')", id, Owner)) == 1;
    // Acknowledging a card is not evidence of completion. Re-read records through owner-scoped services.
    private async Task<Handoff> Verify(Handoff handoff, CancellationToken ct)
    {
        var action = handoff.Action;
        if (action.Targets is not [var target]) return handoff;
        Handoff Ready(Target actual) => handoff with { Action = action with { State = "Ready", Targets = [actual] } };
        if (action.Tool == "SaveJob" && Guid.TryParse(target.ListingKey, out var key))
        {
            var saved = (await jobs.Search(null, null, ct)).FirstOrDefault(j => j.SourceUrl?.EndsWith("/" + key.ToString(), StringComparison.OrdinalIgnoreCase) == true);
            if (saved != null) return Ready(new(saved.Id));
        }
        if (target.JobId is not Guid job) return handoff;
        if (action.Tool == "AnalyzeJob" && await matches.Existing(job, ct) != null) return Ready(target);
        if (action.Tool == "MatchResume" && target.VersionId is Guid version)
        {
            var report = (await matches.History(job, version, ct)).FirstOrDefault(r => r.Status == "Completed");
            if (report != null && (await matches.Get(report.Id, ct)).Status == "Completed") return Ready(new(job, report.Id, version));
        }
        if (action.Tool == "GenerateCoverLetter" && target.ReportId is Guid id && (await matches.Letters(id, ct)).Count > 0) return Ready(target);
        return handoff;
    }

    public async Task<AgentRun> Control(Guid id, RunControl input, CancellationToken ct)
    {
        var run = await Get(id, ct);
        if (input.Action == "cancel")
        {
            return await store.Scoped(Owner, ct, async () => (await store.Rows(ct, """
                update agent_runs set state='Cancelled',lease=null,revision=revision+1,updated_at=clock_timestamp()
                where id=$1 and owner_id=$2 and state in ('Running','Waiting','Queued')
                returning id,state,revision,updated_at,payload
                """, Read, id, Owner)).SingleOrDefault() ?? throw Conflict());
        }
        if (run.Revision != input.Revision) throw Conflict();
        var p = run.Data;
        var state = "Queued";
        switch (input.Action)
        {
            case "retry" when run.State == "Failed":
                await Check(p.Request, ct);
                p = p with { Error = null };
                break;
            case "continue" when run.State == "Waiting":
                var last = p.Log[^1];
                var req = p.Request with { JobId = input.JobId ?? p.Request.JobId, VersionId = input.VersionId ?? p.Request.VersionId };
                await Check(req, ct);
                if (last.Action.State is "SelectCV" or "SelectJob" or "Build" or "NeedMatch")
                {
                    if (last.Action.State == "SelectCV" && req.VersionId == null || last.Action.State == "SelectJob" && req.JobId == null)
                        throw new KnowledgeException(400, "Select the required job or CV before continuing.");
                    p = p with { Request = req, Log = p.Log[..^1] };
                }
                else
                {
                    p.Log[^1] = await Verify(last with { Acknowledged = true }, ct);
                    p = p with { Request = req };
                }
                break;
            default: throw Conflict();
        }
        return await store.Scoped(Owner, ct, async () => (await store.Rows(ct, """
            update agent_runs set state=$1,payload=$2::jsonb,revision=revision+1,attempts=0,lease=null,due=now(),updated_at=now()
            where id=$3 and owner_id=$4 and revision=$5 returning id,state,revision,updated_at,payload
            """, Read, state, JsonSerializer.Serialize(p), id, Owner, input.Revision)).SingleOrDefault() ?? throw Conflict());
    }

    // Only the coordinator selects across owners. It never reads a goal, note or tool result.
    public static async Task<Lease?> Claim(CareerDbContext db, CancellationToken ct, Guid? only = null)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var cmd = new NpgsqlCommand("""
                update careerpilot.agent_runs set state='Running',lease=gen_random_uuid(),attempts=attempts+1,
                   due=clock_timestamp()+interval '3 minutes',updated_at=clock_timestamp(),revision=revision+1
                where id=(select id from careerpilot.agent_runs where state in ('Queued','Running')
                   and due<=clock_timestamp() and ($1::uuid is null or id=$1)
                   order by due limit 1 for update skip locked)
                returning id,owner_id,lease,attempts
                """, (NpgsqlConnection)db.Database.GetDbConnection());
            cmd.Parameters.Add(new NpgsqlParameter { Value = (object?)only ?? DBNull.Value });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            return await r.ReadAsync(ct) ? new(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetInt32(3)) : null;
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    public async Task Process(Lease lease, CancellationToken stopping)
    {
        if (lease.Owner != Owner) throw Missing();
        var run = await Get(lease.Id, stopping);
        if (run.State != "Running") return;
        var p = run.Data;
        async Task Commit(string state, int wait = 0)
        {
            await store.Scoped(Owner, stopping, () => store.Execute(stopping, """
                update agent_runs set payload=$1::jsonb,state=$2,lease=null,updated_at=clock_timestamp(),revision=revision+1,
                  attempts=case when $3::int between 1 and 60 then attempts else 0 end,due=clock_timestamp()+make_interval(secs=>$3::int)
                where id=$4 and owner_id=$5 and state='Running' and lease=$6 and revision=$7
                """, JsonSerializer.Serialize(p), state, wait, lease.Id, Owner, lease.Token, run.Revision));
        }
        if (lease.Attempt > 3) { p = p with { Error = "Interrupted repeatedly. Retry to resume." }; await Commit("Failed"); return; }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        timeout.CancelAfter(TimeSpan.FromSeconds(100));
        var ct = timeout.Token;
        var next = "Queued";
        p = p with { NextAt = null };
        try
        {
            var notes = await Check(p.Request, ct);
            var valid = await store.Scoped(Owner, ct, () => store.Rows(ct, "select 1 from agent_runs where id=$1 and owner_id=$2 and lease=$3", r => r.GetInt32(0), lease.Id, Owner, lease.Token));
            if (valid.Count == 0) return;
            var team = new AgentTeam(ai);
            if (p.Plan.Length == 0)
            {
                p = p with { Plan = await team.Plan(p, notes, ct) };
            }
            else if (p.Log.Length < p.Plan.Length)
            {
                var req = p.Request;
                var chat = new ChatRequest(null, 0, req.Goal, true, req.Provider, req.Model, req.JobId, req.VersionId);
                var history = p.Log.Select((x, i) => new Turn(i + 1, "", "", [x.Action], run.Updated)).ToArray();
                var tools = new CareerTools(jobs, matches, store, chat, history, discover);
                var result = await team.Execute(p, notes, tools, ct);
                p = p with { Log = [.. p.Log, result] };
                if (result.Action.State is not ("Ready" or "Empty" or "NoEvidence")) next = "Waiting";
            }
            else
            {
                var review = await team.Reflect(p, notes, ct);
                p = p with { Reviews = [.. p.Reviews, review] };
                if (review.Repair != null) p = p with { Plan = [.. p.Plan, review.Repair] };
                else if ((p.Past?.Length ?? 0) + 1 < p.Request.Cycles)
                {
                    var now = DateTimeOffset.UtcNow;
                    p = new Progress(p.Request, [], [], [], Past: [.. p.Past ?? [], new Cycle(now, p.Log, p.Reviews)], NextAt: now.AddDays(1));
                    await Commit("Queued", 86400);
                    return;
                }
                else next = review.Verdict == "complete" ? "Completed" : "Partial";
            }
        }
        catch (Exception ex) when (!stopping.IsCancellationRequested)
        {
            if (lease.Attempt < 3 && ex is KnowledgeException { Transient: true } or OperationCanceledException or NpgsqlException { IsTransient: true })
            {
                await Commit("Queued", lease.Attempt * 15);
                return;
            }
            p = p with { Error = ex is KnowledgeException known ? known.Message : "This step could not be verified. Check the selection and retry." };
            next = "Failed";
        }
        await Commit(next);
    }
}
