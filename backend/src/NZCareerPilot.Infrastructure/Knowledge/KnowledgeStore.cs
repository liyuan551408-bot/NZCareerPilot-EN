using Microsoft.EntityFrameworkCore;
using Npgsql;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Resumes;
using System.Text.Json;

namespace NZCareerPilot.Infrastructure.Knowledge;

public sealed partial class KnowledgeStore(CareerDbContext db, ICurrentUser current, IResumeLibrary library,
    IEmbeddingService embeddings, IEvidenceSelector selector) : IResumeKnowledgeSearch
{
    private Guid Owner => current.Id ?? throw new KnowledgeException(401, "Sign in first.");
    private Models Config => embeddings.Models;
    private static KnowledgeException Missing() => new(404, "CV or index not found.");
    private static KnowledgeException Changed() => new(409, "CV, index or AI settings changed. Refresh and confirm again.");
    private NpgsqlConnection Connection => (NpgsqlConnection)db.Database.GetDbConnection();

    private NpgsqlCommand Command(string sql, params object[] args)
    {
        var cmd = new NpgsqlCommand(sql, Connection);
        foreach (var value in args) cmd.Parameters.Add(new NpgsqlParameter { Value = value });
        return cmd;
    }

    internal async Task<int> Execute(CancellationToken ct, string sql, params object[] args)
    {
        await using var command = Command(sql,args);
        return await command.ExecuteNonQueryAsync(ct);
    }

    internal async Task<List<T>> Rows<T>(CancellationToken ct, string sql, Func<NpgsqlDataReader,T> read, params object[] args)
    {
        await using var cmd = Command(sql,args);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        List<T> results = [];
        while (await reader.ReadAsync(ct)) results.Add(read(reader));
        return results;
    }

    // Keep the role and owner local to this transaction, including on pooled connections.
    internal async Task<T> Scoped<T>(Guid owner, CancellationToken ct, Func<Task<T>> work,
        Func<Task>? lockVersion = null)
    {
        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(ct) : null;
        if (lockVersion != null) await lockVersion();
        await Execute(ct, "set local role careerpilot_rag; set local search_path=careerpilot,extensions,pg_catalog");
        await Execute(ct, "select set_config('careerpilot.owner',$1,true)",owner.ToString());
        try
        {
            var result = await work();
            if (tx != null) await tx.CommitAsync(ct);
            return result;
        }
        finally
        {
            if (tx == null) await Execute(CancellationToken.None, "reset role; reset search_path");
        }
    }

    private void Confirm(Permission p, bool ask = false)
    {
        if (!p.Consent) throw new KnowledgeException(400, "Explicit permission is required.");
        if (!Config.Available) throw new KnowledgeException(503, "AI is not configured.");
        if (p.Provider != Config.Provider || p.Model != Config.Model || p.Dimensions != Config.Dimensions ||
            ask && p.GenerationModel != Config.GenerationModel) throw Changed();
    }

    public async Task<Preview> Preview(Guid version, CancellationToken ct) =>
        Chunker.Split(await library.Get(version, ct) ?? throw Missing());

    private const string JobSql = """
        select i.id,j.status,count(*)::int,count(e.embedding)::int,
               i.provider=$1 and i.model=$2 and i.dimensions=$3,i.active,i.created_at
        from resume_indexes i join indexing_jobs j using(id,owner_id)
        join resume_chunks c using(id,owner_id,provider,model,dimensions)
        join resume_embeddings e using(owner_id,provider,model,dimensions,digest)
        where i.owner_id=$4 and
        """;
    private static Job ReadJob(NpgsqlDataReader r) => new(r.GetGuid(0),r.GetString(1),r.GetInt32(2),r.GetInt32(3),r.GetBoolean(4));

    public async Task<KnowledgeState> State(Guid version, CancellationToken ct)
    {
        _ = await library.Get(version,ct) ?? throw Missing();
        return await Scoped(Owner,ct,async () =>
        {
            var jobs = await Rows(ct, JobSql + " i.version_id=$5 group by i.id,j.status order by i.created_at desc",
                r => (Job: ReadJob(r), Active:r.GetBoolean(5)), Config.Provider,Config.Model,Config.Dimensions,Owner,version);
            return new KnowledgeState(jobs.FirstOrDefault().Job,jobs.FirstOrDefault(x => x.Active && x.Job.Compatible).Job?.Id);
        });
    }

    public Task<Job> GetJob(Guid id, CancellationToken ct) => Scoped(Owner,ct,async () =>
        (await Rows(ct, JobSql+" i.id=$5 group by i.id,j.status", ReadJob,
            Config.Provider,Config.Model,Config.Dimensions,Owner,id)).SingleOrDefault() ?? throw Missing());

    public async Task<Guid> Build(Guid version, Permission p, CancellationToken ct)
    {
        Confirm(p);
        var cv = await library.Get(version,ct) ?? throw Missing();
        var preview = Chunker.Split(cv);
        if (preview.SourceHash != p.SourceHash) throw Changed();
        if (preview.Chunks.Count is 0 or > 1000) throw new KnowledgeException(422, "Review your CV. Supply 1–1000 passages.");
        var data = JsonSerializer.Serialize(preview.Chunks.Select(c => new {
            seq=c.Sequence, section=c.Section, source=c.Source, line=c.Line, pos=c.Start, body=c.Text,
            digest=Chunker.Hash("v1:" + c.Text)
        }));
        return await Scoped(Owner,ct,async () =>
        {
            var prior = await Rows(ct,"""
                select j.status from resume_indexes i join indexing_jobs j using(id,owner_id)
                where i.version_id=$1 and i.owner_id=$2 for update of j
                """,r=>r.GetString(0),version,Owner);
            if (prior.Any(s=>s is "Queued" or "Building") || prior.Contains("Ready") && !p.Rebuild) throw Changed();
            var id = Guid.NewGuid();
            await Execute(ct,"""
                insert into resume_indexes(id,owner_id,resume_id,version_id,source_hash,provider,model,dimensions)
                values($1,$2,$3,$4,$5,$6,$7,$8)
                """,id,Owner,cv.ResumeId,version,p.SourceHash,p.Provider,p.Model,p.Dimensions);
            await Execute(ct,"""
                insert into resume_embeddings(owner_id,provider,model,dimensions,digest)
                select distinct $1,$2,$3,$4,item->>'digest' from jsonb_array_elements($5::jsonb) item
                on conflict do nothing
                """,Owner,p.Provider,p.Model,p.Dimensions,data);
            await Execute(ct,"""
                insert into resume_chunks
                select $1,$2,seq,section,source,line,pos,body,$3,$4,$5,digest
                from jsonb_to_recordset($6::jsonb) as c(seq int,section text,source text,line int,pos int,body text,digest text)
                """,id,Owner,p.Provider,p.Model,p.Dimensions,data);
            await Execute(ct,"insert into indexing_jobs(id,owner_id,status) values($1,$2,'Queued')",id,Owner);
            await Execute(ct,"delete from resume_indexes where version_id=$1 and not active and id<>$2",version,id);
            return id;
        },async () =>
        {
            var locked = await Rows(ct,"""
                select v.reviewed_at from careerpilot.resume_versions v join careerpilot.resumes r on r.id=v.resume_id
                where v.id=$1 and r.owner_id=$2 for update of v
                """,r=>r.IsDBNull(0)?(DateTimeOffset?)null:r.GetFieldValue<DateTimeOffset>(0),version,Owner);
            if (locked.Count!=1 || locked[0]!=cv.ReviewedAt) throw Changed();
        });
    }

    public Task<int> Remove(Guid version, CancellationToken ct) => Scoped(Owner,ct,async () =>
    {
        await Execute(ct,"delete from match_reports where owner_id=$1 and version_id=$2",Owner,version);
        return await Execute(ct,"delete from resume_indexes where owner_id=$1 and version_id=$2",Owner,version);
    });

    public Task<int> Cancel(Guid id, CancellationToken ct) => Scoped(Owner,ct,() =>
        Execute(ct,"update indexing_jobs set status='Cancelled',lease=null where id=$1 and status in ('Queued','Building')",id));

    public Task<int> Retry(Guid id, Permission p, CancellationToken ct)
    {
        Confirm(p);
        return Scoped(Owner,ct,async () =>
        {
            var n = await Execute(ct,"""
                update indexing_jobs j set status='Queued',attempts=0,due=now(),lease=null from resume_indexes i
                where j.id=$1 and j.id=i.id and j.status in ('Failed','Cancelled') and i.source_hash=$2
                and i.provider=$3 and i.model=$4 and i.dimensions=$5
                """,id,p.SourceHash,p.Provider,p.Model,p.Dimensions);
            if (n!=1) throw Changed();
            return n;
        });
    }
}
