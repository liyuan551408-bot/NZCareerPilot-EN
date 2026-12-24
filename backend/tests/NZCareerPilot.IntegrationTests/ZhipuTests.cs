using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NZCareerPilot.Application.Resumes;
using NZCareerPilot.Infrastructure.Resumes;

namespace NZCareerPilot.IntegrationTests;

public partial class JobsApiTests
{
    private sealed class ZhipuResponse(string reason, string content) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("https://open.bigmodel.cn/api/paas/v4/chat/completions", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer test-key", request.Headers.Authorization?.ToString());
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Equal("glm-4-flash", body.GetProperty("model").GetString());
            Assert.Equal("json_object", body.GetProperty("response_format").GetProperty("type").GetString());
            Assert.Equal("1: BSc\n2: C#", body.GetProperty("messages")[1].GetProperty("content").GetString());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { choices = new[] { new { finish_reason = reason, message = new { content } } } })
            };
        }
    }

    [Theory]
    [InlineData("stop", 2, true)]
    [InlineData("length", 2, false)]
    [InlineData("stop", 3, false)]
    public async Task ZhipuOnlyAcceptsCompleteAndGroundedResults(string finish, int line, bool valid)
    {
        var content = JsonSerializer.Serialize(new { education = new[]{1}, experience = Array.Empty<int>(),
            projects = Array.Empty<int>(), skills = new[]{line} });
        using var client = new HttpClient(new ZhipuResponse(finish, content));
        var extractor = new ZhipuResumeExtractor(client, "test-key", "glm-4-flash");
        var task = extractor.Extract("BSc\nC#", CancellationToken.None);
        if (valid) Assert.Equal(new ResumeReview("BSc", "", "", "C#"), await task);
        else await Assert.ThrowsAsync<ExtractionException>(() => task);
    }

    private sealed class LiveZhipuFactAttribute : FactAttribute
    {
        public LiveZhipuFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("CAREERPILOT_ZHIPU_TEST") != "1")
                Skip = "Set CAREERPILOT_ZHIPU_TEST=1 to send the synthetic fixture to GLM-4-Flash.";
        }
    }

    [LiveZhipuFact]
    public async Task LiveGlm4FlashReviewsSyntheticCv()
    {
        using var app = CreateApp();
        using var alice = Login(app);
        var options = await alice.GetFromJsonAsync<JsonElement>(Versions + "/parsing");
        Assert.Equal("Zhipu", options.GetProperty("provider").GetString());
        Assert.Equal("glm-4-flash", options.GetProperty("model").GetString());
        Assert.True(options.GetProperty("available").GetBoolean());
        var upload = await Upload(alice, Resumes, "Sample.docx", WordFile());
        var path = upload.Headers.Location!.AbsolutePath + "/parsing";
        var result = await alice.PostAsJsonAsync(path, new { consent = true, provider = "Zhipu", model = "glm-4-flash" });
        result.EnsureSuccessStatusCode();
        var review = await result.Content.ReadFromJsonAsync<ResumeReview>();
        Assert.Contains("BSc", review!.Education);
        Assert.Contains("Intern", review.Experience);
        Assert.Contains("课程管理", review.Projects);
        Assert.Contains("SQL", review.Skills);
    }
}
