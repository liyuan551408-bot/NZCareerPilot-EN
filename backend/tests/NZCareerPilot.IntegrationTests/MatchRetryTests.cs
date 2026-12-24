using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Infrastructure.Knowledge;
using NZCareerPilot.Infrastructure.Matching;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace NZCareerPilot.IntegrationTests;
public sealed class MatchRetryTests
{
    private sealed class Model(bool correct) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var term = ++Calls == 2 && correct ? "SQL" : "Invented";
            var content = JsonSerializer.Serialize(new { items = new[] { new { term, kind = "Technical Skills", required = true } } });
            var choices = new[] { new { finish_reason = "stop", message = new { content } } };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { choices }) });
        }
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RechecksEvidenceOnlyOnce(bool correct)
    {
        var model = new Model(correct);
        using var client = new HttpClient(model);
        var service = new MatchAi(new KnowledgeAi(client, "test", new("Zhipu", "embedding-3", 1024, "glm-4-flash", true)));
        var job = JobResponse.From(new JobRequest("Developer","Example","NZ","SQL").ToPosting(Guid.NewGuid()));
        var result = service.Parse(job, default);
        if (correct) Assert.Equal("SQL",Assert.Single((await result).Requirements).Term);
        else await Assert.ThrowsAsync<KnowledgeException>(()=>result);
        Assert.Equal(2,model.Calls);
    }
}
