using System.Text.Json;
using NZCareerPilot.Application.Agent;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Resumes;
using NZCareerPilot.Infrastructure.Knowledge;
using NZCareerPilot.Infrastructure.Matching;

namespace NZCareerPilot.Infrastructure.Agent;

public sealed class CareerAgent(ICurrentUser user, KnowledgeStore kb, KnowledgeAi client,
    JobService jobs, IResumeLibrary library, MatchService matches, NZCareerPilot.Infrastructure.Career.DiscoveryService? discover = null, AgentMemory? memory = null) : ICareerAgent
{
    private Guid Owner => user.Id ?? throw new KnowledgeException(401, "Sign in first.");
    private static KnowledgeException Missing() => new(404, "Conversation or selected record is unavailable.");
    private static KnowledgeException Conflict() => new(409, "Conversation or model changed. Reload or start a new chat.");
    private static Conversation Header(Npgsql.NpgsqlDataReader row) =>
        new(row.GetGuid(0), row.GetString(1), row.GetString(2), row.GetString(3), row.GetInt32(4), row.GetFieldValue<DateTimeOffset>(5));

    public Task<List<Conversation>> List(CancellationToken ct) => kb.Scoped(Owner, ct, () => kb.Rows(ct,
        "select id,title,provider,model,revision,updated_at from agent_threads where owner_id=$1 order by updated_at desc", Header, Owner));

    public Task<Transcript> Read(Guid thread, CancellationToken ct) => kb.Scoped(Owner, ct, async () =>
    {
        var header = (await kb.Rows(ct, "select id,title,provider,model,revision,updated_at from agent_threads where id=$1 and owner_id=$2",
            Header, thread, Owner)).SingleOrDefault() ?? throw Missing();
        var turns = await kb.Rows(ct, """
            select ordinal,content,reply,actions,created_at from agent_turns
            where thread_id=$1 and owner_id=$2 and ordinal<=$3 order by ordinal
            """, r => new Turn(r.GetInt32(0), r.GetString(1), r.GetString(2), JsonSerializer.Deserialize<AgentAction[]>(r.GetString(3))!,
                r.GetFieldValue<DateTimeOffset>(4)), thread, Owner, header.Revision);
        return new Transcript(header, turns);
    });

    public async Task<bool> Delete(Guid thread, CancellationToken ct) => await kb.Scoped(Owner, ct, () =>
        kb.Execute(ct, "delete from agent_threads where id=$1 and owner_id=$2", thread, Owner)) == 1;

    public async Task<Transcript> Send(ChatRequest request, CancellationToken ct)
    {
        if (!request.Consent || string.IsNullOrWhiteSpace(request.Message) || request.Message.Length > 1200)
            throw new KnowledgeException(400, "Confirm sharing and enter up to 1,200 characters.");
        if (!client.Models.Available) throw new KnowledgeException(503, "AI is not configured.");
        if (request.Provider != client.Models.Provider || request.Model != client.Models.GenerationModel) throw Conflict();
        var history = request.ThreadId is Guid thread ? await Read(thread, ct) : null;
        if ((history?.Thread.Revision ?? 0) != request.Revision || request.Revision >= 50 ||
           history != null && (history.Thread.Provider != request.Provider || history.Thread.Model != request.Model)) throw Conflict();
        if (request.JobId is Guid job && await jobs.Get(job, ct) == null) throw Missing();
        if (request.VersionId is Guid version && await library.Get(version, ct) == null) throw Missing();
        var previous = history?.Turns.TakeLast(6).ToArray() ?? [];
        var tools = new CareerTools(jobs, matches, kb, request, previous, discover);
        var notes = request.MemoryIds is { Length: > 0 } ? await (memory ?? throw Missing()).Resolve(request.MemoryIds, ct) : Array.Empty<string>();
        var (reply, actions) = await AgentLoop.Run(client, tools, request, previous, ct, notes);
        var id = request.ThreadId ?? Guid.NewGuid();
        await kb.Scoped(Owner, ct, async () =>
        {
            if (history == null) await kb.Execute(ct, """
                insert into agent_threads(id,owner_id,title,provider,model) values($1,$2,left($3,64),$4,$5)
                """, id, Owner, request.Message.Trim(), request.Provider, request.Model);
            var updated = await kb.Execute(ct, """
                update agent_threads set revision=revision+1,updated_at=clock_timestamp()
                where id=$1 and owner_id=$2 and revision=$3
                """, id, Owner, request.Revision);
            if (updated != 1) throw Conflict();
            return await kb.Execute(ct, """
                insert into agent_turns(thread_id,owner_id,ordinal,content,reply,actions)
                values($1,$2,$3,$4,$5,$6::jsonb)
                """, id, Owner, request.Revision + 1, request.Message.Trim(), reply, JsonSerializer.Serialize(actions));
        });
        return await Read(id, ct);
    }
}
