using System.Text.Json;
using NZCareerPilot.Application.Knowledge;
using Npgsql;

namespace NZCareerPilot.Infrastructure.Knowledge;

public sealed partial class KnowledgeStore
{
    private static Chunk Passage(NpgsqlDataReader r) =>
        new(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetInt32(3),r.GetInt32(4),r.GetString(5));

    public Task<List<Chunk>> Chunks(Guid version, CancellationToken ct, string? section = null) =>
        Scoped(Owner,ct,()=>Rows(ct,"""
            select seq,section,source,line,start_pos,body from resume_chunks c join resume_indexes i using(id,owner_id)
            where i.owner_id=$1 and i.version_id=$2 and i.active and ($3='' or section=$3) order by seq
            """,Passage,Owner,version,section ?? ""));

    public Task<List<Chunk>> GetResumeSkills(Guid version,CancellationToken ct) => Chunks(version,ct,"Technical skills");
    public Task<List<Chunk>> GetProjectExperience(Guid version,CancellationToken ct) => Chunks(version,ct,"Projects");
    public Task<List<Chunk>> GetWorkExperience(Guid version,CancellationToken ct) => Chunks(version,ct,"Work experience");

    private Task<bool> Check(Guid version,Permission p,CancellationToken ct) => Scoped(Owner,ct,async () =>
    {
        var matches = await Rows(ct,"""
            select 1 from resume_indexes where owner_id=$1 and version_id=$2 and id=$3 and active
              and provider=$4 and model=$5 and dimensions=$6 and source_hash=$7
            """,r=>r.GetInt32(0),Owner,version,p.IndexId ?? Guid.Empty,p.Provider,p.Model,p.Dimensions,p.SourceHash);
        if (matches.Count==0) throw Changed();
        return true;
    });

    public async Task<List<Hit>> SearchResumeKnowledge(Guid version, Permission p, CancellationToken ct)
    {
        Confirm(p);
        if (string.IsNullOrWhiteSpace(p.Question) || p.Question.Length>500 || p.TopK is <1 or >10)
            throw new KnowledgeException(400,"Enter a question of up to 500 characters and select 1–10 results.");
        await Check(version,p,ct);
        var vector = (await embeddings.Embed([p.Question.Trim()],ct)).Single();
        return await Scoped(Owner,ct,()=>Rows(ct,"""
            with scoped as materialized (
              select seq,section,source,line,start_pos,body,embedding from resume_indexes i
              join resume_chunks c using(id,owner_id,provider,model,dimensions)
              join resume_embeddings e using(owner_id,provider,model,dimensions,digest)
              where i.owner_id=$1 and i.version_id=$2 and i.id=$3 and i.active
                and i.provider=$4 and i.model=$5 and i.dimensions=$6 and embedding is not null
            )
            select seq,section,source,line,start_pos,body,1-(embedding <=> $7::vector) as score
            from scoped order by score desc,seq limit $8
            """,r=>new Hit(Passage(r),r.GetDouble(6)),Owner,version,p.IndexId!.Value,p.Provider,p.Model,p.Dimensions,
            JsonSerializer.Serialize(vector),p.TopK));
    }

    public async Task<Answer> Ask(Guid version,Permission p,CancellationToken ct)
    {
        Confirm(p,true);
        var hits = await SearchResumeKnowledge(version,p,ct);
        var evidence = hits.Where(h=>h.Score>0).ToList();
        if (evidence.Count>0) await Check(version,p,ct);
        int[] ids = evidence.Count==0 ? [] : await selector.Select(p.Question!,evidence,ct);
        await Check(version,p,ct);
        var text = ids.Length==0 ? "This CV does not provide enough evidence to answer that question." :
            string.Join("\n\n",ids.Select(i=>
            {
                var c = evidence.Single(h=>h.Chunk.Sequence==i).Chunk;
                return $"{c.Section} [{i}]\n{c.Text}";
            }));
        return new(text,ids,hits);
    }
}
