using System.Text.Json;
using NZCareerPilot.Application.Resumes;

namespace NZCareerPilot.Infrastructure.Resumes;

public sealed class ZhipuResumeExtractor(HttpClient client, string? key, string model)
    : LineResumeExtractor(client, key, model)
{
    public override string Provider => "Zhipu";
    protected override string Endpoint => "https://open.bigmodel.cn/api/paas/v4/chat/completions";

    protected override object BuildBody(string input) => new
    {
        model = Model,
        messages = new[]
        {
            new { role = "system", content = Instructions },
            new { role = "user", content = input }
        },
        response_format = new { type = "json_object" },
        temperature = 0.1,
        max_tokens = 4096,
        stream = false
    };

    protected override string ReadOutput(JsonElement root)
    {
        var choice = root.GetProperty("choices").EnumerateArray().Single();
        if (choice.GetProperty("finish_reason").GetString() != "stop")
            throw new ExtractionException(Invalid);
        return choice.GetProperty("message").GetProperty("content").GetString() ?? "";
    }
}
