using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NZCareerPilot.Application.Resumes;
using NZCareerPilot.Domain.Resumes;
using NZCareerPilot.Infrastructure.Resumes;

namespace NZCareerPilot.IntegrationTests;

public partial class JobsApiTests
{
    private sealed class AiResponse(string output) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Assert.Equal("https://api.openai.com/v1/responses", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            Assert.False(body.GetProperty("store").GetBoolean());
            var format = body.GetProperty("text").GetProperty("format");
            Assert.True(format.GetProperty("strict").GetBoolean());
            Assert.False(format.GetProperty("schema").GetProperty("additionalProperties").GetBoolean());
            Assert.Contains("1: EDUCATION", body.GetProperty("input").GetString());
            Assert.DoesNotContain("Private.docx", body.ToString());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    status = "completed",
                    output = new[] { new { type = "message", content = new[] { new { type = "output_text", text = output } } } }
                })
            };
        }
    }

    [Fact]
    public async Task ExtractionNeedsConsentAndOwnershipAndDoesNotSaveThePreview()
    {
        var handler = new AiResponse("""{"education":[2],"experience":[4],"projects":[],"skills":[]}""");
        using var app = CreateApp().WithWebHostBuilder(host => host.ConfigureTestServices(services =>
            services.AddSingleton<IResumeExtractor>(new OpenAiResumeExtractor(
                new HttpClient(handler) { BaseAddress = new Uri("https://api.openai.com/v1/") },
                "test-key", "test-model"))));
        using var alice = Login(app);
        using var bob = Login(app);
        using var guest = app.CreateClient();
        var created = await Upload(alice, Resumes, "Private.docx", WordFile());
        var url = created.Headers.Location!;
        var path = url.AbsolutePath + "/parsing";
        var confirmed = new { consent = true, provider = "OpenAI", model = "test-model" };
        Assert.Equal(HttpStatusCode.Conflict, (await alice.PostAsJsonAsync(path, confirmed with { provider = "Zhipu" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await alice.PostAsJsonAsync(path, confirmed with { model = "different" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync(path, confirmed)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync(path, confirmed)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync(path, new { consent = false })).StatusCode);
        Assert.Equal(0, handler.Calls);
        var response = await alice.PostAsJsonAsync(path, confirmed);
        response.EnsureSuccessStatusCode();
        var preview = await response.Content.ReadFromJsonAsync<ResumeReview>();
        Assert.Equal("BSc", preview!.Education);
        Assert.Equal("Intern", preview.Experience);
        Assert.Equal("", preview.Skills);
        Assert.Equal(1, handler.Calls);
        Assert.Equal("C#, SQL", (await alice.GetFromJsonAsync<ResumeVersion>(url))!.Skills);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"education":[3],"experience":[],"projects":[],"skills":[]}""")]
    [InlineData("""{"education":[1],"experience":[1],"projects":[],"skills":[]}""")]
    [InlineData("""{"education":["Invented"],"experience":[],"projects":[],"skills":[]}""")]
    public async Task InvalidModelOutputIsRejected(string output)
    {
        using var client = new HttpClient(new AiResponse(output)) { BaseAddress = new Uri("https://api.openai.com/v1/") };
        var service = new OpenAiResumeExtractor(client, "test-key", "test-model");
        await Assert.ThrowsAsync<ExtractionException>(() => service.Extract("EDUCATION\nBSc", CancellationToken.None));
    }
}
