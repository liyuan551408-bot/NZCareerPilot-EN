using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NZCareerPilot.Application.Career;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Infrastructure;
using NZCareerPilot.Infrastructure.Career;
using NZCareerPilot.Infrastructure.Jobs;
using NZCareerPilot.Infrastructure.Knowledge;
using System.Net;
using System.Net.Http.Json;

namespace NZCareerPilot.IntegrationTests;

public partial class JobsApiTests
{
    private sealed class TestBoards : IBoards
    {
        public Listing Job = new(Guid.NewGuid().ToString(), "Graduate Developer", "Test Ltd", "Auckland", "Hybrid", "FullTime", "React, SQL and C#.", DateTimeOffset.UtcNow, "https://jobs.ashbyhq.com/test/demo", "Unknown", null, null, null);
        public Task<Board> Read(CancellationToken ct) => Task.FromResult(new Board([Job], DateTimeOffset.UtcNow, []));
    }
    [Fact]
    public async Task CareerToolsRequireManualSave()
    {
        var actor = new Actor();
        var opts = new DbContextOptionsBuilder<CareerDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new CareerDbContext(opts, actor);
        var feed = new TestBoards();
        var repo = new JobRepository(db);
        using var http = new HttpClient(new Plan("SaveJob", "{}"));
        var ai = new KnowledgeAi(http, "test", new("Zhipu", "embedding-3", 1024, "glm-4-flash", true));
        var discover = new DiscoveryService(db, actor, repo, feed, ai);
        var chat = Chat("Find React roles.");
        var tools = new NZCareerPilot.Infrastructure.Agent.CareerTools(new JobService(repo, actor), null!, null!, chat, [], discover);
        var found = await tools.SearchJobs("React", default);
        Assert.Single(found.Targets);
        var action = await NZCareerPilot.Infrastructure.Agent.AgentLoop.Run(ai, tools, chat, [], default);
        Assert.Equal("ConfirmSave", Assert.Single(action.Actions).State);
        Assert.Empty(await db.Jobs.ToListAsync());
    }
    [Fact]
    public void CareerFiltersPreserveUnknownUnlessStrict()
    {
        var row = new TestBoards().Job;
        var p = new Preferences("Developer", "Auckland", "C#,React,Java", "Hybrid", "Graduate", 50000, 90000, true, 7);
        Assert.Equal(3, Assert.Single(DiscoveryService.Rank([row], p, new())).Signals.Length);
        Assert.Empty(DiscoveryService.Rank([row], p with { ConfirmedOnly = true }, new()));
        Assert.Empty(DiscoveryService.Rank([row with { Visa = "Restrictions stated" }, row with { Max = 40000 }, row with { Published = row.Published.AddDays(-30) }], p, new()));
    }
    [Fact]
    public async Task CareerFlowProtectsDataAndResetsStages()
    {
        var feed = new TestBoards();
        using var app = CreateApp().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IBoards>(feed)));
        using var alice = Login(app);
        using var bob = Login(app, sub: Guid.NewGuid().ToString());
        const string root = "/api/v1/career/";
        using var guest = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(root + "discover")).StatusCode);
        (await alice.PutAsJsonAsync(root + "preferences", new Preferences(Skills: "SQL"))).EnsureSuccessStatusCode();
        Assert.Empty((await bob.GetFromJsonAsync<Discovery>(root + "discover"))!.Preferences.Skills);
        Assert.Single((await alice.GetFromJsonAsync<Discovery>(root + "discover"))!.Results);
        var key = root + "discover/" + feed.Job.Key;
        var job = await (await alice.PostAsync(key, null)).Content.ReadFromJsonAsync<Guid>();
        Assert.Equal(job, await (await alice.PostAsync(key, null)).Content.ReadFromJsonAsync<Guid>());
        Assert.Empty((await bob.GetFromJsonAsync<NZCareerPilot.Application.Career.Plan[]>(root + "plans"))!);
        var p = Assert.Single((await alice.GetFromJsonAsync<NZCareerPilot.Application.Career.Plan[]>(root + "plans"))!);
        var change = new Change(p.Updated, 0, 0, true, p.Steps[0].Due);
        (await alice.PatchAsJsonAsync(root + "plans/" + job, change)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await alice.PatchAsJsonAsync(root + "plans/" + job, change)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PatchAsJsonAsync(root + "plans/" + job, change)).StatusCode);
        (await alice.PatchAsJsonAsync("/api/v1/applications/" + job + "/status", new { status = "Interview" })).EnsureSuccessStatusCode();
        var plan = Assert.Single((await alice.GetFromJsonAsync<NZCareerPilot.Application.Career.Plan[]>(root + "plans"))!);
        Assert.False(plan.Steps[0].Done);
        Assert.Equal("Interview", plan.Stage);
        var practice = root + "practice/";
        var session = await (await alice.PostAsync(practice + job, null)).Content.ReadFromJsonAsync<Practice>();
        var url = practice + session!.Id + "/answer";
        var a = new PracticeAnswer(0, "Synthetic answer", null);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync(url, a)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await alice.PostAsJsonAsync(url, a with { Approval = new(false, "Zhipu", "glm-4-flash") })).StatusCode);
        (await alice.PostAsJsonAsync(url, a)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await alice.PostAsJsonAsync(url, a)).StatusCode);
        for (int i = 1; i < 3; i++) (await alice.PostAsJsonAsync(url, a with { Revision = i })).EnsureSuccessStatusCode();
        var finished = Assert.Single((await alice.GetFromJsonAsync<NZCareerPilot.Application.Career.Plan[]>(root + "plans"))!);
        Assert.True(finished.Steps[0].Done);
        Assert.Empty((await bob.GetFromJsonAsync<Practice[]>(practice + job))!);
        (await alice.DeleteAsync(Route + "/" + job)).EnsureSuccessStatusCode();
        Assert.Empty((await alice.GetFromJsonAsync<Practice[]>(practice + job))!);
    }
    private sealed class CareerFactAttribute : FactAttribute
    {
        public CareerFactAttribute() { if (Environment.GetEnvironmentVariable("CAREERPILOT_CAREER_TEST") != "1") Skip = "Opt in to live boards, Postgres and synthetic AI calls."; }
    }
    [CareerFact]
    public async Task LiveCareerServices()
    {
        using var app = CreateApp();
        using var scope = app.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var ct = CancellationToken.None;
        var boards = await sp.GetRequiredService<IBoards>().Read(ct);
        Assert.Empty(boards.Failed);
        Assert.NotEmpty(boards.Jobs);
        var actor = new Actor();
        var options = new DbContextOptionsBuilder<CareerDbContext>().UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("CareerPilot")).Options;
        await using var db = new CareerDbContext(options, actor);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"insert into auth.users(id) values ({actor.Id!.Value})");
        var ai = sp.GetRequiredService<KnowledgeAi>();
        Assert.Equal("Zhipu", ai.Models.Provider);
        var feed = new TestBoards();
        var discover = new DiscoveryService(db, actor, new JobRepository(db), feed, ai);
        await discover.Configure(new(Skills: "SQL"), ct);
        var job = await discover.Save(feed.Job.Key, ct);
        var plan = Assert.Single(await new Workflow(db).List(ct));
        Assert.Equal(job, plan.JobId);
        var result = await discover.Rerank(new(new(true, "Zhipu", ai.Models.Model), "SQL developer", [feed.Job.Key]), ct);
        Assert.NotNull(Assert.Single(result).Similarity);
        var coach = new Coach(db, ai, null!);
        var p = await coach.Start(job, null, ct);
        var next = await coach.Respond(p.Id, new(0, "I want to build accessible React interfaces and learn SQL from the team.", new(true, "Zhipu", ai.Models.GenerationModel)), ct);
        Assert.NotNull(next.Rounds[0].FollowUp);
        await tx.RollbackAsync();
    }
}
