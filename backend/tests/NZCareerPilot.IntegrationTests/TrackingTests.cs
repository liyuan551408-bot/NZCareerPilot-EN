using System.Net;
using System.Net.Http.Json;
using NZCareerPilot.Application.Jobs;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace NZCareerPilot.IntegrationTests;

public partial class JobsApiTests
{
    [Fact]
    [Trait("Category", "Postgres")]
    public async Task PostgresReadOnlyTrackingSmokeTest()
    {
        if (Environment.GetEnvironmentVariable("CAREERPILOT_POSTGRES_TEST") != "1") return;
        using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.ConfigureTestServices(ConfigureAuth));
        using var user = Login(app);
        Assert.Empty((await user.GetFromJsonAsync<NZCareerPilot.Application.Resumes.ResumeSummary[]>(Resumes))!);
        Assert.Empty((await user.GetFromJsonAsync<NZCareerPilot.Application.Knowledge.Chunk[]>($"{Versions}/{Guid.NewGuid()}/chunks"))!);
        Assert.Equal(HttpStatusCode.NotFound,(await user.GetAsync($"/api/v1/indexing-jobs/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await user.GetAsync($"{Resumes}/{Guid.NewGuid()}/versions")).StatusCode);
        Assert.Empty((await user.GetFromJsonAsync<NZCareerPilot.Application.Matching.Summary[]>("/api/v1/matches/recommended-jobs"))!);
        Assert.Equal(HttpStatusCode.NotFound,(await user.GetAsync($"/api/v1/matches/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await user.GetAsync("/api/v1/profile/work-eligibility")).StatusCode);
        Assert.Empty((await user.GetFromJsonAsync<JobResponse[]>("/api/v1/jobs"))!);
        Assert.Empty((await user.GetFromJsonAsync<ApplicationView[]>("/api/v1/applications"))!);
        Assert.Empty((await user.GetFromJsonAsync<ActivityView[]>("/api/v1/activities"))!);
    }

    [Fact]
    public async Task TrackingIsPrivateAndOnlyRecordsActualChanges()
    {
        using var app = CreateApp();
        using var alice = Login(app);
        using var bob = Login(app);
        using var guest = app.CreateClient();
        const string list = "/api/v1/applications";
        const string feed = "/api/v1/activities";
        var result = await alice.PostAsJsonAsync(Route, Sample);
        var job = await result.Content.ReadFromJsonAsync<JobResponse>();
        var url = $"{list}/{job!.Id}/status";
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(list)).StatusCode);
        Assert.Equal("Saved", Assert.Single((await alice.GetFromJsonAsync<ApplicationView[]>(list))!).Status);
        Assert.Empty((await bob.GetFromJsonAsync<ApplicationView[]>(list))!);
        Assert.Empty((await bob.GetFromJsonAsync<ActivityView[]>(feed))!);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PatchAsJsonAsync(url, new { status = "Offer" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await alice.PatchAsJsonAsync(url, new { status = "3" })).StatusCode);
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.OK, (await alice.PatchAsJsonAsync(url, new { status = "Applied" })).StatusCode);
        Assert.Equal("Applied", Assert.Single((await alice.GetFromJsonAsync<ApplicationView[]>(list))!).Status);
        var events = await alice.GetFromJsonAsync<ActivityView[]>(feed);
        Assert.Equal(new[] { "Applied", "Saved" }, events!.Select(e => e.Status));
        await alice.DeleteAsync(result.Headers.Location);
        Assert.Empty((await alice.GetFromJsonAsync<ActivityView[]>(feed))!);
        Assert.Empty((await alice.GetFromJsonAsync<ApplicationView[]>(list))!);
    }
}
