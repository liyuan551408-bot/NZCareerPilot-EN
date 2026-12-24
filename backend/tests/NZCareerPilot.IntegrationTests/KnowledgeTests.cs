using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Resumes;
using NZCareerPilot.Infrastructure;
using NZCareerPilot.Infrastructure.Knowledge;
using NZCareerPilot.Infrastructure.Resumes;
using System.Net;
using System.Net.Http.Json;

namespace NZCareerPilot.IntegrationTests;

public partial class JobsApiTests
{
    private sealed class Actor : ICurrentUser { public Guid? Id { get; set; } = Guid.NewGuid(); }

    [Fact]
    public async Task PreviewIsPrivateAndAiRequiresConsent()
    {
        using var app = CreateApp();
        using var alice = Login(app);
        using var bob = Login(app);
        var upload = await Upload(alice, Resumes, "Synthetic.docx", WordFile());
        var url = upload.Headers.Location!.AbsolutePath;
        var preview = await alice.GetFromJsonAsync<Preview>(url + "/chunks/preview");
        Assert.Equal(4, preview!.Chunks.Count);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync(url + "/chunks/preview")).StatusCode);
        var p = new Permission(false, "Zhipu", "embedding-3", 1024, preview.SourceHash);
        foreach (var path in new[] { "/indexing", "/ask", "/search" })
            Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync(url + path, p)).StatusCode);
    }

    private sealed class RagFactAttribute : FactAttribute
    {
        public RagFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("CAREERPILOT_RAG_TEST") != "1")
                Skip = "Opt in to PostgreSQL and Zhipu with synthetic documents.";
        }
    }

    private sealed class RateLimited(Models models) : IEmbeddingService
    {
        public Models Models => models;
        public Task<float[][]> Embed(string[] texts, CancellationToken ct) =>
            throw new KnowledgeException(502, "Synthetic rate limit", true);
    }

    [RagFact]
    public async Task LiveKnowledgeWithSyntheticDocuments()
    {
        using var app = CreateApp();
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var config = services.GetRequiredService<IConfiguration>();
        var ai = services.GetRequiredService<IEmbeddingService>();
        Assert.Equal(new Models("Zhipu", "embedding-3", 1024, "glm-4-flash", true), ai.Models);
        var actor = new Actor();
        var owner = actor.Id!.Value;
        var ct = CancellationToken.None;
        var options = new DbContextOptionsBuilder<CareerDbContext>().UseNpgsql(config.GetConnectionString("CareerPilot")).Options;
        await using var db = new CareerDbContext(options, actor);
        await using var tx = await db.Database.BeginTransactionAsync();
        // Only visible within this transaction. No real accounts or documents are queried.
        await db.Database.ExecuteSqlInterpolatedAsync($"insert into auth.users(id) values ({owner})");
        var library = new ResumeLibrary(db, actor);
        var store = new KnowledgeStore(db, actor, library, ai, services.GetRequiredService<IEvidenceSelector>());
        var pdf = (await library.Upload(null, "Synthetic.pdf", new MemoryStream(PdfFile()), ct))!;
        var doc = (await library.Upload(pdf.ResumeId, "Synthetic.docx", new MemoryStream(WordFile()), ct))!;
        foreach (var cv in new[] { pdf, doc })
        {
            var preview = await store.Preview(cv.Id, ct);
            var p = new Permission(true, "Zhipu", "embedding-3", 1024, preview.SourceHash, "glm-4-flash",
                Question: cv == pdf ? "Which web technologies are listed?" : "What database query language is listed?");
            var id = await store.Build(cv.Id, p, ct);
            p = p with { IndexId = id };
            if (cv == pdf)
            {
                var limited = new KnowledgeStore(db, actor, library, new RateLimited(ai.Models),
                    services.GetRequiredService<IEvidenceSelector>());
                Assert.True(await limited.ProcessNext(ct, id));
                Assert.Equal("Queued", (await store.GetJob(id, ct)).Status);
                Assert.False(await limited.ProcessNext(ct, id));
                await db.Database.ExecuteSqlInterpolatedAsync($"update careerpilot.indexing_jobs set due=now() where id={id}");
            }
            Assert.True(await store.ProcessNext(ct, id));
            Assert.Equal("Ready", (await store.GetJob(id, ct)).Status);
            Assert.Equal(id, (await store.State(cv.Id, ct)).ActiveId);
            var answer = await store.Ask(cv.Id, p, ct);
            Assert.NotEmpty(answer.Citations);
            Assert.Contains(cv == pdf ? "React" : "SQL", answer.Text);
            Assert.All(answer.Citations, i => Assert.Contains(answer.Sources, h => h.Chunk.Sequence == i));
            actor.Id = Guid.NewGuid();
            Assert.Empty(await store.Chunks(cv.Id, ct));
            await Assert.ThrowsAsync<KnowledgeException>(() => store.GetJob(id, ct));
            await Assert.ThrowsAsync<KnowledgeException>(() => store.SearchResumeKnowledge(cv.Id, p, ct));
            actor.Id = owner;
            if (cv == doc)
            {
                var results = await store.SearchResumeKnowledge(cv.Id, p with { Question = "课程管理项目", TopK = 1 }, ct);
                Assert.Equal("Projects", Assert.Single(results).Chunk.Section);
                Assert.Empty((await store.Ask(cv.Id, p with { Question = "Which medical school awarded me an MD?" }, ct)).Citations);
                var rebuild = await store.Build(cv.Id, p with { Rebuild = true }, ct);
                Assert.Equal(preview.Chunks.Count, (await store.GetJob(rebuild, ct)).Completed);
                await store.Cancel(rebuild, ct);
                Assert.Equal("Cancelled", (await store.GetJob(rebuild, ct)).Status);
                await store.Retry(rebuild, p, ct);
                await store.ProcessNext(ct, rebuild);
                Assert.Equal(rebuild, (await store.State(cv.Id, ct)).ActiveId);
                await library.Review(cv.Id, new ResumeReview("BSc", "Intern", "Updated", "SQL"), ct);
                Assert.Empty(await store.Chunks(cv.Id, ct));
                Assert.NotEmpty(await store.Chunks(pdf.Id, ct));
                db.ChangeTracker.Clear();
                await Assert.ThrowsAsync<KnowledgeException>(() => store.Build(cv.Id, p, ct));
                var revised = await store.Preview(cv.Id, ct);
                var newId = await store.Build(cv.Id, p with { SourceHash = revised.SourceHash }, ct);
                await store.ProcessNext(ct, newId);
                Assert.Equal("Updated", Assert.Single(await store.GetProjectExperience(cv.Id, ct)).Text);
                Assert.Equal("SQL", Assert.Single(await store.GetResumeSkills(cv.Id, ct)).Text);
                Assert.Equal("Intern", Assert.Single(await store.GetWorkExperience(cv.Id, ct)).Text);
            }
        }
        await library.Delete(pdf.ResumeId, ct);
        Assert.Empty(await store.Chunks(pdf.Id, ct));
        Assert.Equal(0, await db.Database.SqlQuery<int>($"select count(*)::int as \"Value\" from careerpilot.resume_embeddings where owner_id={owner}").SingleAsync());
        await tx.RollbackAsync();
    }
}
