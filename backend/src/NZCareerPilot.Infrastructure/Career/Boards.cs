using System.Text.Json;
using System.Text.RegularExpressions;
using NZCareerPilot.Application.Career;
using NZCareerPilot.Application.Knowledge;

namespace NZCareerPilot.Infrastructure.Career;

public sealed class Boards(HttpClient http) : IBoards
{
    private readonly SemaphoreSlim gate = new(1);
    private Board? current;
    private DateTimeOffset retryAt;
    private static readonly string[] Companies = ["Xero", "Halter", "Tracksuit"];
    public async Task<Board> Read(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (retryAt > now) return Stale(now);
            if (current != null && current.Updated.AddMinutes(current.Failed.Length == 0 ? 30 : 3) > now) return current;
            var batches = await Task.WhenAll(Companies.Select(c => Fetch(c, ct)));
            var failed = Companies.Where((c, i) => batches[i] == null).ToArray();
            if (failed.Length == Companies.Length)
            {
                retryAt = now.AddMinutes(2);
                return Stale(now);
            }
            return current = new(batches.SelectMany(b => b ?? []).DistinctBy(j => j.Key).OrderByDescending(j => j.Published).ToArray(), now, failed);
        }
        finally { gate.Release(); }
    }

    private Board Stale(DateTimeOffset now) => current != null && current.Updated.AddHours(3) > now
        ? current with { Failed = Companies } : throw new KnowledgeException(503, "Recruitment feeds are unavailable. Try again shortly.");
    private async Task<List<Listing>?> Fetch(string company, CancellationToken ct)
    {
        try
        {

            using var response = await http.GetAsync("https://api.ashbyhq.com/posting-api/job-board/" + company.ToLowerInvariant() + "?includeCompensation=true", ct);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            List<Listing> results = [];
            foreach (var row in json.RootElement.GetProperty("jobs").EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("isListed", out var listed) || listed.ValueKind != JsonValueKind.True) continue;
                string Field(string key) => row.TryGetProperty(key, out var val) && val.ValueKind == JsonValueKind.String ? val.GetString()!.Trim() : "";
                var city = Field("location");
                var country = row.TryGetProperty("address", out var address) && address.ValueKind == JsonValueKind.Object &&
                    address.TryGetProperty("postalAddress", out var postal) && postal.ValueKind == JsonValueKind.Object &&
                    postal.TryGetProperty("addressCountry", out var code) && code.ValueKind == JsonValueKind.String ? code.GetString() : null;
                if (country is "New Zealand" or "NZ" or "NZL")
                {
                    if (city.Length == 0) city = "New Zealand";
                }
                else if (!string.IsNullOrWhiteSpace(country)) continue;
                var url = Field("jobUrl");
                var text = Field("descriptionPlain");
                var title = Field("title");
                if ((string.IsNullOrWhiteSpace(country) && !Regex.IsMatch(city, @"\b(NZ|New Zealand|Auckland|Christchurch|Wellington|Hamilton, New Zealand|Canterbury, NZ|Tauranga|Dunedin|Waikato|Queenstown)\b", RegexOptions.IgnoreCase))
                   || !url.StartsWith("https://jobs.ashbyhq.com/" + company + "/", StringComparison.OrdinalIgnoreCase)
                   || !Guid.TryParseExact(url.Split('/').Last(), "D", out var id) || title == "" || text == "" || !DateTimeOffset.TryParse(Field("publishedAt"), out var date)) continue;
                var visa = Regex.IsMatch(text, @"\b(no visa sponsorship|cannot (provide |offer )?(visa )?sponsor(ship)?|unable to sponsor|must (already )?have (the )?(legal )?right to work)\b", RegexOptions.IgnoreCase) ? "Restrictions stated" :
                    Regex.IsMatch(text, @"\b(we (offer|provide) visa sponsorship|visa sponsorship is available)\b", RegexOptions.IgnoreCase) ? "Offered" : "Unknown";
                var salary = row.TryGetProperty("compensation", out var pay) && pay.ValueKind == JsonValueKind.Object && pay.TryGetProperty("scrapeableCompensationSalarySummary", out var label) && label.ValueKind == JsonValueKind.String ? label.GetString() : null;
                int? min = null, max = null;
                if (salary != null && salary.Contains("NZD") && Regex.IsMatch(salary, "year|annual", RegexOptions.IgnoreCase))
                {
                    var values = Regex.Matches(salary.Replace(",", ""), @"\b\d{5,6}\b").Select(m => int.Parse(m.Value)).ToArray();
                    if (values.Length == 2 && values[0] <= values[1]) { min = values[0]; max = values[1]; }
                }
                results.Add(new(id.ToString(), title, company, city, Field("workplaceType"), Field("employmentType"), text, date.ToUniversalTime(), url, visa, salary, min, max));
            }
            return results;
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or IOException) { return null; }
    }
}
