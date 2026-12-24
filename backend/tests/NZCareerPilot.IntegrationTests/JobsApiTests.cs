using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NZCareerPilot.Infrastructure;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using NZCareerPilot.Application.Jobs;

namespace NZCareerPilot.IntegrationTests;

public partial class JobsApiTests
{
    private static WebApplicationFactory<Program> CreateApp()
    {
        var name = Guid.NewGuid().ToString();
        return new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.ConfigureTestServices(services =>
            {
                ConfigureAuth(services);
                services.RemoveAll<IDbContextOptionsConfiguration<CareerDbContext>>();
                services.AddDbContext<CareerDbContext>(options => options.UseInMemoryDatabase(name));
            }));
    }

    private const string Route = "/api/v1/jobs";
    private static readonly JobRequest Sample = new("Developer", "Test Ltd", "Auckland", "C#");

    [Fact]
    public async Task CreateFilterUpdateAndDelete()
    {
        using var app = CreateApp();
        using var client = Login(app);
        var result = await client.PostAsJsonAsync(Route, Sample);
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        var url = result.Headers.Location!.AbsolutePath;
        var job = await client.GetFromJsonAsync<JobResponse>(url);
        Assert.NotNull(job);
        Assert.Equal($"{Route}/{job.Id}", url);

        await client.PostAsJsonAsync(Route, Sample with { Location = "Wellington" });
        await client.PostAsJsonAsync(Route, Sample with { Title = "Designer" });
        var matches = await client.GetFromJsonAsync<JobResponse[]>(Route + "?keyword=dev&location=AUCK");
        Assert.Equal(job, Assert.Single(matches!));

        var edit = await client.PutAsJsonAsync(url, Sample with { Title = "Engineer" });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal(job with { Title = "Engineer" }, await client.GetFromJsonAsync<JobResponse>(url));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(url, Sample)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(url)).StatusCode);
    }

    [Fact]
    public async Task InvalidWritesLeaveStoredDataUnchanged()
    {
        using var app = CreateApp();
        using var client = Login(app);
        var invalid = await client.PostAsJsonAsync(Route, Sample with { Company = " " });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var created = await client.PostAsJsonAsync(Route, Sample);
        var edit = await client.PutAsJsonAsync(created.Headers.Location,
            Sample with { Title = "Changed", SalaryMin = 8, SalaryMax = 5 });
        Assert.Equal(HttpStatusCode.BadRequest, edit.StatusCode);
        var jobs = await client.GetFromJsonAsync<JobResponse[]>(Route);
        Assert.Equal(Sample.Title, Assert.Single(jobs!).Title);
    }
}


