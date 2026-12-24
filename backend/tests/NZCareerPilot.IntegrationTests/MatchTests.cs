using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Matching;
using NZCareerPilot.Infrastructure;
using NZCareerPilot.Infrastructure.Jobs;
using NZCareerPilot.Infrastructure.Knowledge;
using NZCareerPilot.Infrastructure.Matching;
using NZCareerPilot.Infrastructure.Resumes;
using System.Net;
using System.Net.Http.Json;

namespace NZCareerPilot.IntegrationTests;

public partial class JobsApiTests
{
    [Fact]
    public async Task MatchEndpointsNeedLoginAndExplicitPermission()
    {
        using var app = CreateApp();
        using var guest = app.CreateClient();
        using var alice = Login(app);
        var job = Guid.NewGuid();
        var input = new Consent(false, Guid.NewGuid(), Guid.NewGuid(), "test", "test", "test", "Zhipu", "embedding-3", "glm-4-flash", 1024);
        foreach (var route in new[] { $"/api/v1/jobs/{job}/matches", $"/api/v1/jobs/{job}/analysis", $"/api/v1/matches/{job}/cover-letters" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync(route, input)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync(route, input)).StatusCode);
        }
    }

    private sealed class MatchFactAttribute : FactAttribute
    {
        public MatchFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("CAREERPILOT_MATCH_TEST") != "1")
                Skip = "Opt in to synthetic PostgreSQL and Zhipu job matching.";
        }
    }

    [MatchFact]
    public async Task LiveMatchingFromSyntheticCv()
    {
        using var app = CreateApp();
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var config = services.GetRequiredService<IConfiguration>();
        var ai = services.GetRequiredService<KnowledgeAi>();
        Assert.Equal("Zhipu", ai.Models.Provider);
        var actor = new Actor();
        var owner = actor.Id!.Value;
        var ct = CancellationToken.None;
        var options = new DbContextOptionsBuilder<CareerDbContext>().UseNpgsql(config.GetConnectionString("CareerPilot")).Options;
        await using var db = new CareerDbContext(options, actor);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"insert into auth.users(id) values ({owner})");
        var library = new ResumeLibrary(db, actor);
        var kb = new KnowledgeStore(db, actor, library, ai, ai);
        var jobs = new JobService(new JobRepository(db), actor);
        var matches = new MatchService(actor, jobs, library, kb, ai, new MatchAi(ai), new Scoring(new()));
        var job = await jobs.Create(new("Graduate developer", "Synthetic Ltd", "Auckland",
            "Full-time\nRequired skills: C#, SQL.\nPreferred: Docker.\nEducation: BSc.\nMust have valid NZ work rights."), ct);
        var cv = (await library.Upload(null, "Synthetic.docx", new MemoryStream(WordFile()), ct))!;
        var preview = await kb.Preview(cv.Id, ct);
        var index = await kb.Build(cv.Id, new(true, "Zhipu", "embedding-3", 1024, preview.SourceHash), ct);
        await kb.ProcessNext(ct, index);
        await matches.UpdateProfile(new(true, false, false), ct);
        var a = (await matches.Preview(job.Id, cv.Id, ct)).Authorization with { ConsentGiven = true };
        await Assert.ThrowsAsync<KnowledgeException>(() => matches.MatchResume(job.Id, a with { JobHash = "stale" }, ct));
        var id = await matches.MatchResume(job.Id, a, ct);
        Assert.Equal(id, await matches.MatchResume(job.Id, a, ct));
        var lease = await MatchService.Claim(db, ct, id);
        await matches.Run(lease!, ct);
        var report = await matches.Get(id, ct);
        Assert.True(report.Status == "Completed", report.Error);
        Assert.NotNull(report.Result!.Score);
        Assert.Contains(report.Result.Decisions, d => d.Status == "Matched" && d.Evidence != null);
        Assert.Contains(report.Result.Gaps, g => report.Result.Job.Requirements.Any(r => r.Id == g.Requirement && r.Term == "Docker"));
        Assert.Equal("Eligible (self-reported)", report.Result.Eligibility);
        Assert.Single(await matches.RecommendJobs(cv.Id, ct));
        await Assert.ThrowsAsync<KnowledgeException>(() => matches.GenerateCoverLetter(id, a, ct));
        var letter = await matches.GenerateCoverLetter(id, a with { LetterFor = id }, ct);
        Assert.Contains(job.Title, letter.Content);
        Assert.NotEmpty(letter.Citations);
        actor.Id = Guid.NewGuid();
        await Assert.ThrowsAsync<KnowledgeException>(() => matches.Get(id, ct));
        Assert.Empty(await matches.History(job.Id, null, ct));
        Assert.Empty(await matches.Letters(id, ct));
        Assert.Equal(0, await matches.DeleteLetter(letter.Id, ct));
        Assert.Equal(0, await matches.Remove(id, ct));
        actor.Id = owner;
        await matches.UpdateProfile(new(false, true, null), ct);
        Assert.Equal("Outdated", (await matches.Get(id, ct)).Status);
        await kb.Remove(cv.Id, ct);
        Assert.Empty(await matches.Letters(id, ct));
        Assert.Empty(await matches.History(job.Id, null, ct));
        await tx.RollbackAsync();
    }
}
