using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Knowledge;

namespace NZCareerPilot.Infrastructure.Knowledge;

public sealed partial class KnowledgeStore
{
    private record Lease(Guid Id, Guid Owner, Guid Token, int Attempts);

    // The coordinator only leases job metadata. Load text under the owner's RLS scope.
    public async Task<bool> ProcessNext(CancellationToken ct, Guid? only = null)
    {
        await db.Database.OpenConnectionAsync(ct);
        Lease? lease;
        try
        {
            lease = (await Rows(ct, """
                update careerpilot.indexing_jobs set status='Building',due=now()+interval '2 minutes',
                  lease=gen_random_uuid(),attempts=attempts+1
                where id=(select id from careerpilot.indexing_jobs where status in ('Queued','Building')
                  and due<=now() and ($1::uuid is null or id=$1)
                  order by due limit 1 for update skip locked)
                returning id,owner_id,lease,attempts
                """,r=>new Lease(r.GetGuid(0),r.GetGuid(1),r.GetGuid(2),r.GetInt32(3)),(object?)only ?? DBNull.Value)).SingleOrDefault();
        }
        finally { await db.Database.CloseConnectionAsync(); }
        if (lease == null) return false;
        var id = lease.Id;
        try
        {
            if (!Config.Available || lease.Attempts>3) throw Changed();
            var pending = await Scoped(lease.Owner,ct,async () =>
            {
                if (!await Valid()) throw Changed();
                return await Rows(ct,"""
                    select distinct c.digest,c.body from resume_chunks c
                    join resume_embeddings e using(owner_id,provider,model,dimensions,digest)
                    where c.id=$1 and e.embedding is null limit 8
                    """,r=>(Digest:r.GetString(0),Body:r.GetString(1)),id);
            });
            var batch = new List<string>();
            var size = 0;
            foreach (var item in pending)
            {
                size += Encoding.UTF8.GetByteCount(item.Body);
                if (size>2800 && batch.Count>0) break;
                batch.Add(item.Body);
            }
            var vectors = batch.Count==0 ? [] : await embeddings.Embed(batch.ToArray(),ct);
            await Scoped(lease.Owner,ct,async () =>
            {
                if (!await Valid()) return false;
                if (batch.Count>0)
                {
                    var payload = JsonSerializer.Serialize(vectors.Select((v,i)=>new { digest=pending[i].Digest, vec=v }));
                    await Execute(ct,"""
                        update resume_embeddings e set embedding=(p->>'vec')::vector
                        from jsonb_array_elements($1::jsonb) p where e.digest=p->>'digest' and e.owner_id=$2
                          and e.provider=$3 and e.model=$4 and e.dimensions=$5 and e.embedding is null
                        """,payload,lease.Owner,Config.Provider,Config.Model,Config.Dimensions);
                }
                var missing = await Rows(ct,"""
                    select 1 from resume_chunks c join resume_embeddings e using(owner_id,provider,model,dimensions,digest)
                    where c.id=$1 and e.embedding is null limit 1
                    """,r=>r.GetInt32(0),id);
                if (missing.Count>0)
                    await Execute(ct,"update indexing_jobs set status='Queued',attempts=0,due=now(),lease=null where id=$1",id);
                else
                {
                    await Execute(ct,"""
                        delete from resume_indexes where version_id=(select version_id from resume_indexes where id=$1) and id<>$1
                        """,id);
                    await Execute(ct,"update resume_indexes set active=true where id=$1",id);
                    await Execute(ct,"update indexing_jobs set status='Ready',lease=null where id=$1",id);
                }
                return true;
            });
        }
        catch (KnowledgeException e)
        {
            await Scoped(lease.Owner,ct,()=>Execute(ct,"""
                update indexing_jobs set status=$1,lease=null,due=now()+interval '10 seconds'*attempts
                where id=$2 and lease=$3
                """,e.Transient && lease.Attempts<3 ? "Queued":"Failed",id,lease.Token));
        }
        return true;

        async Task<bool> Valid() => (await Rows(ct,"""
            select 1 from indexing_jobs j join resume_indexes i using(id,owner_id)
            where id=$1 and j.lease=$2 and i.provider=$3 and i.model=$4 and i.dimensions=$5 for update of j
            """,r=>r.GetInt32(0),id,lease.Token,Config.Provider,Config.Model,Config.Dimensions)).Count==1;
    }
}
