using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NZCareerPilot.Application.Hiring;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Career;
using NZCareerPilot.Infrastructure;
using NZCareerPilot.Infrastructure.Hiring;
using NZCareerPilot.Infrastructure.Jobs;
using NZCareerPilot.Infrastructure.Career;
using NZCareerPilot.Infrastructure.Knowledge;
using Decision = NZCareerPilot.Application.Hiring.Decision;
namespace NZCareerPilot.IntegrationTests;

public partial class JobsApiTests
{
    private const string Portal = "/api/v1/portal/";
    private static readonly Enrol Org = new("Synthetic NZ", "https://example.test", "example@example.test");
    private static readonly Vacancy RoleInput = new("Graduate Engineer", "Auckland", "Help maintain reliable .NET services.", "Hybrid", "FullTime");
    private static readonly Apply Pitch = new("Test Candidate", "person@example.test", "Hello", "Synthetic CV text", true, 1);
    [Fact]
    public async Task PortalGuardsAndTransitions()
    {
        var boss = Guid.NewGuid();
        using var app = CreateApp().WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.AddSingleton(new PortalAdmins([boss])); s.AddSingleton<IBoards>(new TestBoards());
        }));
        using var admin = Login(app, sub: boss.ToString());
        using var org = Login(app);
        using var other = Login(app, sub: Guid.NewGuid().ToString());
        using var candidate = Login(app, sub: Guid.NewGuid().ToString());
        using var guest = app.CreateClient();
        const string employer = Portal + "employer";
        const string review = Portal + "admin/";
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(employer)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await candidate.GetAsync(Portal + "admin")).StatusCode);
        var company = await (await org.PostAsJsonAsync(employer, Org)).Content.ReadFromJsonAsync<CompanyView>();
        Assert.Equal("Pending", company!.Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await org.PostAsJsonAsync(employer + "/jobs", RoleInput)).StatusCode);
        var path = review + "company/" + company.Id;
        var approve = new Decision("Approved", 1);
        Assert.Equal(HttpStatusCode.Forbidden, (await org.PostAsJsonAsync(path, approve)).StatusCode);
        (await admin.PostAsJsonAsync(path, approve)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(path, approve)).StatusCode);
        var competitor = await (await other.PostAsJsonAsync(employer, Org with { Name = "Other NZ" })).Content.ReadFromJsonAsync<CompanyView>();
        (await admin.PostAsJsonAsync(review + "company/" + competitor!.Id, approve)).EnsureSuccessStatusCode();
        var job = await (await org.PostAsJsonAsync(employer + "/jobs", RoleInput)).Content.ReadFromJsonAsync<Guid>();
        var listing = Portal + "jobs/" + job;
        Assert.Equal(HttpStatusCode.NotFound, (await candidate.GetAsync(listing)).StatusCode);
        (await admin.PostAsJsonAsync(review + "opening/" + job, new Decision("Published", 0))).EnsureSuccessStatusCode();
        var board = await candidate.GetFromJsonAsync<Discovery>("/api/v1/career/discover");
        Assert.Contains(board!.Results, x => x.Job.Key == job.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await org.PostAsJsonAsync(listing + "/apply", Pitch)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await candidate.PostAsJsonAsync(listing + "/apply", Pitch with { Consent = false })).StatusCode);
        var id = await (await candidate.PostAsJsonAsync(listing + "/apply", Pitch)).Content.ReadFromJsonAsync<Guid>();
        Assert.Equal(HttpStatusCode.Conflict, (await candidate.PostAsJsonAsync(listing + "/apply", Pitch)).StatusCode);
        Assert.Empty((await other.GetFromJsonAsync<EmployerView>(employer))!.Candidates);
        Assert.DoesNotContain(Pitch.Resume, await admin.GetStringAsync(Portal + "admin"));
        var next = employer + "/applications/" + id;
        var invite = new Decision("Interview", 0);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(next, invite)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync(employer + "/jobs/" + job + "/close?revision=1", null)).StatusCode);
        (await org.PostAsJsonAsync(next, invite)).EnsureSuccessStatusCode();
        Assert.Equal("Interview", Assert.Single((await candidate.GetFromJsonAsync<ApplicationStatus[]>(Portal + "applications"))!).Status);
        (await admin.PostAsJsonAsync(path, new Decision("Suspended", 2, "Check identity"))).EnsureSuccessStatusCode();
        Assert.Empty((await org.GetFromJsonAsync<EmployerView>(employer))!.Candidates);
        Assert.Equal(HttpStatusCode.NotFound, (await candidate.GetAsync(listing)).StatusCode);
        (await admin.PostAsJsonAsync(path, new Decision("Approved", 3))).EnsureSuccessStatusCode();
        Assert.Equal(Pitch.Resume, Assert.Single((await org.GetFromJsonAsync<EmployerView>(employer))!.Candidates).Resume);
        (await candidate.PostAsync(Portal + "applications/" + id + "/withdraw?revision=1", null)).EnsureSuccessStatusCode();
        Assert.Empty((await org.GetFromJsonAsync<EmployerView>(employer))!.Candidates);
        Assert.Equal(5, (await admin.GetFromJsonAsync<AdminView>(Portal + "admin"))!.Events.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(employer, Org)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(employer)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await candidate.GetAsync(employer)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await org.GetAsync(Portal + "admin")).StatusCode);
        foreach (var user in new[] { admin, org })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync(Route)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync(Portal + "applications")).StatusCode);
        }
    }
    [Fact]
    public async Task PortalPostgresRoundtrip()
    {
        if (Environment.GetEnvironmentVariable("CAREERPILOT_POSTGRES_TEST") != "1") return;
        using var app = CreateApp();
        using var scope = app.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var owner = Guid.NewGuid(); var moderator = Guid.NewGuid(); var applicant = Guid.NewGuid();
        var actor = new Actor { Id = owner };
        var ct = CancellationToken.None;
        var options = new DbContextOptionsBuilder<CareerDbContext>().UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("CareerPilot")).Options;
        await using var db = new CareerDbContext(options, actor);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"insert into auth.users(id) values ({owner}),({moderator}),({applicant})");
        var service = new HiringService(db, actor, new([moderator]));
        var org = await service.Register(Org, ct);
        actor.Id = moderator;
        await service.Review("company", org.Id, new("Approved", org.Revision), ct);
        actor.Id = owner;
        var job = await service.Submit(RoleInput, ct);
        actor.Id = moderator;
        await service.Review("opening", job, new("Published", 0), ct);
        actor.Id = applicant;
        var discover = new DiscoveryService(db, actor, new JobRepository(db), new TestBoards(), sp.GetRequiredService<KnowledgeAi>());
        var saved = await discover.Save(job.ToString(), ct);
        Assert.Equal("CareerPilot", (await new JobRepository(db).Find(saved, ct))!.SourceType);
        var id = await service.Send(job, Pitch, ct);
        actor.Id = owner;
        Assert.Equal(id, Assert.Single((await service.Employer(ct)).Candidates).Id);
        await service.Advance(id, new("Interview", 0), ct);
        actor.Id = applicant;
        await service.Withdraw(id, 1, ct);
        actor.Id = owner;
        Assert.Empty((await service.Employer(ct)).Candidates);
        await service.Close(job, 1, ct);
        await Assert.ThrowsAsync<KnowledgeException>(() => service.Posting(job, ct));
        await tx.RollbackAsync(ct);
    }
}
