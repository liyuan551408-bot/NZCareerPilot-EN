using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NZCareerPilot.Application.Agent;
using NZCareerPilot.Application.Career;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Matching;
using NZCareerPilot.Infrastructure;
using NZCareerPilot.Infrastructure.Agent;
using NZCareerPilot.Infrastructure.Career;
using NZCareerPilot.Infrastructure.Jobs;
using NZCareerPilot.Infrastructure.Knowledge;
using NZCareerPilot.Infrastructure.Matching;
using NZCareerPilot.Infrastructure.Resumes;

namespace NZCareerPilot.IntegrationTests;

public partial class JobsApiTests
{
    private static Mission Goal(string text = "List my saved jobs.") => new(text, true, "Zhipu", "glm-4-flash", null, null);
    private sealed class StudioFactAttribute : FactAttribute
    {
        public StudioFactAttribute() { if (Environment.GetEnvironmentVariable("CAREERPILOT_STUDIO_TEST") != "1") Skip = "Synthetic memory and agent runs on PostgreSQL and Zhipu."; }
    }
    [Fact]
    public async Task StudioRequiresOwnerAndConsent()
    {
        using var app = CreateApp();
        using var guest = app.CreateClient();
        using var client = Login(app);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/v1/agent/runs")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/v1/agent/memory")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/agent/runs", Goal() with { Consent = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/agent/memory", new MemoryRequest("test", false, "Zhipu", "embedding-3", 1024))).StatusCode);
    }
    private sealed class StudioModel(params string[] responses) : HttpMessageHandler
    {
        public int Count { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = await request.Content!.ReadAsStringAsync(ct);
            Assert.DoesNotContain("PrivateTitle", body);
            var content = responses[Count++];
            var choices = new[] { new { finish_reason = "stop", message = new { content } } };
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices }) };
        }
    }
    [Theory]
    [InlineData("""{"steps":[{"tool":"DeleteJob"}]}""")]
    [InlineData("""{"steps":[{"tool":"SaveJob","consent":true}]}""")]
    [InlineData("""{"steps":[{"tool":"SearchJobs","ownerId":"other"}]}""")]
    [InlineData("""{"steps":[{"tool":"AnalyzeJob","position":11}]}""")]
    [InlineData("""{"steps":[]}""")]
    public async Task StudioRejectsUnsafePlan(string payload)
    {
        using var http = new HttpClient(new StudioModel(payload));
        var ai = new KnowledgeAi(http, "test", new("Zhipu", "embedding-3", 1024, "glm-4-flash", true));
        await Assert.ThrowsAsync<KnowledgeException>(() => new AgentTeam(ai).Plan(new(Goal(), [], [], []), [], default));
    }
    [Fact]
    public async Task ReviewerPreventsRepeatingARepair()
    {
        using var http = new HttpClient(new StudioModel("""{"verdict":"repair","reason":"Retry","repair":{"tool":"GetSavedJobs"}}"""));
        var ai = new KnowledgeAi(http, "test", new("Zhipu", "embedding-3", 1024, "glm-4-flash", true));
        var review = await new AgentTeam(ai).Reflect(new(Goal(), [new("GetSavedJobs")], [], []), [], default);
        Assert.Equal("partial", review.Verdict);
        Assert.Null(review.Repair);
    }
    [StudioFact]
    public async Task LiveStudioMemoryAndPlans()
    {
        using var app = CreateApp();
        using var scope = app.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var actor = new Actor();
        var owner = actor.Id!.Value;
        var ct = CancellationToken.None;
        var options = new DbContextOptionsBuilder<CareerDbContext>().UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("CareerPilot")).Options;
        await using var db = new CareerDbContext(options, actor);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"insert into auth.users(id) values ({owner})");
        var library = new ResumeLibrary(db, actor);
        var repo = new JobRepository(db);
        var jobs = new JobService(repo, actor);
        var live = sp.GetRequiredService<KnowledgeAi>();
        Assert.Equal("Zhipu", live.Models.Provider);
        var kb = new KnowledgeStore(db, actor, library, live, live);
        var memory = new AgentMemory(actor, kb, live);
        AgentRuns Service(KnowledgeAi ai) => new(actor, kb, ai, memory, jobs, library,
            new MatchService(actor, jobs, library, kb, ai, new MatchAi(ai), new Scoring(new())), new DiscoveryService(db, actor, repo, new TestBoards(), ai));
        var input = new MemoryRequest("I prefer hybrid software roles in Auckland.", true, "Zhipu", live.Models.Model, live.Models.Dimensions);
        var note = await memory.Save(input, ct);
        var hits = await memory.Recall(input with { Text = "Which workplace and city do I prefer?" }, ct);
        Assert.Equal(note.Id, Assert.Single(hits).Id);
        var saved = await jobs.Create(new("PrivateTitle", "Example", "Auckland", "SQL"), ct);
        var runs = Service(live);
        var task = await runs.Start(Goal("Use GetSavedJobs once to list my saved jobs. No other steps.") with { MemoryIds = [note.Id] }, ct);
        actor.Id = Guid.NewGuid();
        Assert.Empty(await memory.List(ct));
        Assert.False(await memory.Remove(note.Id, ct));
        await Assert.ThrowsAsync<KnowledgeException>(() => memory.Resolve([note.Id], ct));
        Assert.Empty(await runs.List(ct));
        await Assert.ThrowsAsync<KnowledgeException>(() => runs.Control(task.Id, new("cancel", 0), ct));
        actor.Id = owner;
        async Task<AgentRun> Tick(Guid id, KnowledgeAi ai)
        {
            var lease = await AgentRuns.Claim(db, ct, id);
            Assert.NotNull(lease);
            await Service(ai).Process(lease, ct);
            var current = (await runs.List(ct)).Single(x => x.Id == id);
            Assert.True(current.State != "Failed", current.Data.Error);
            return current;
        }
        for (int i = 0; i < 6 && task.State == "Queued"; i++) task = await Tick(task.Id, live);
        Assert.Equal("Completed", task.State);
        Assert.Equal(saved.Id, task.Data.Log.First().Action.Targets.Single().JobId);
        Assert.NotEmpty(task.Data.Reviews);
        var script = new StudioModel(
            """{"steps":[{"tool":"GetSavedJobs"}]}""",
            """{"tool":"GetSavedJobs"}""",
            """{"verdict":"repair","reason":"Add analysis","repair":{"tool":"AnalyzeJob"}}""",
            """{"tool":"AnalyzeJob"}""",
            """{"verdict":"partial","reason":"Requires manual verification."}""");
        using var http = new HttpClient(script);
        var fake = new KnowledgeAi(http, "test", live.Models);
        var second = await runs.Start(Goal("List and analyze the first saved job."), ct);
        var interrupted = await AgentRuns.Claim(db, ct, second.Id);
        Assert.Null(await AgentRuns.Claim(db, ct, second.Id));
        await db.Database.ExecuteSqlInterpolatedAsync($"update careerpilot.agent_runs set due=clock_timestamp()-interval '1 second' where id={second.Id}");
        for (int i = 0; i < 4; i++) second = await Tick(second.Id, fake);
        Assert.Equal("Waiting", second.State);
        Assert.Equal(2, second.Data.Plan.Length);
        Assert.Equal("Review", second.Data.Log.Last().Action.State);
        await runs.Control(second.Id, new("continue", second.Revision), ct);
        second = await Tick(second.Id, fake);
        Assert.Equal("Partial", second.State);
        Assert.True(await runs.Remove(second.Id, ct));
        var recurring = await runs.Start(Goal() with { Cycles = 2 }, ct);
        var daily = new StudioModel("""{"steps":[{"tool":"GetSavedJobs"}]}""", """{"tool":"GetSavedJobs"}""", """{"verdict":"complete","reason":"Listed jobs."}""");
        using var dayClient = new HttpClient(daily);
        var simulator = new KnowledgeAi(dayClient, "test", live.Models);
        for (int i = 0; i < 3; i++) recurring = await Tick(recurring.Id, simulator);
        Assert.NotNull(recurring.Data.NextAt);
        Assert.Single(recurring.Data.Past!);
        Assert.Null(await AgentRuns.Claim(db, ct, recurring.Id));
        await runs.Control(recurring.Id, new("cancel", 0), ct);
        var third = await runs.Start(Goal(), ct);
        var stale = await AgentRuns.Claim(db, ct, third.Id);
        await runs.Control(third.Id, new("cancel", 1), ct);
        await Service(fake).Process(stale!, ct);
        Assert.Equal("Cancelled", (await runs.List(ct)).Single(x => x.Id == third.Id).State);
        Assert.Equal(5, script.Count);
        Assert.True(await memory.Remove(note.Id, ct));
        await tx.RollbackAsync();
    }
}
