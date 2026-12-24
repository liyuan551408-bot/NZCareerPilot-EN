using System.Text.Json;
using NZCareerPilot.Application.Resumes;

namespace NZCareerPilot.Infrastructure.Resumes;

public sealed class OpenAiResumeExtractor(HttpClient client, string? key, string model)
    : LineResumeExtractor(client, key, model)
{
    public override string Provider => "OpenAI";
    protected override string Endpoint => "https://api.openai.com/v1/responses";

    protected override object BuildBody(string input)
    {
        var schema = new
        {
            type = "object",
            properties = Sections.ToDictionary(name => name, _ => new
            {
                type = "array", items = new { type = "integer" }
            }),
            required = Sections,
            additionalProperties = false
        };
        return new
        {
            model = Model,
            store = false,
            max_output_tokens = 4096,
            instructions = Instructions,
            input,
            text = new { format = new { type = "json_schema", name = "cv_sections", strict = true, schema } }
        };
    }

    protected override string ReadOutput(JsonElement root)
    {
        if (root.GetProperty("status").GetString() != "completed") throw new ExtractionException(Invalid);
        var content = root.GetProperty("output").EnumerateArray()
            .Where(item => item.GetProperty("type").GetString() == "message")
            .SelectMany(message => message.GetProperty("content").EnumerateArray()).Single();
        if (content.GetProperty("type").GetString() != "output_text") throw new ExtractionException(Invalid);
        return content.GetProperty("text").GetString() ?? "";
    }
}
