using NZCareerPilot.Infrastructure.Hiring;
using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Career;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Domain.Jobs;
using NZCareerPilot.Infrastructure.Knowledge;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NZCareerPilot.Infrastructure.Career;

public sealed class DiscoveryService(CareerDbContext db, ICurrentUser user, IJobRepository jobs, IBoards boards, KnowledgeAi ai)
{
    private Guid Owner => user.Id ?? throw new KnowledgeException(401, "Sign in first.");
    public async Task<Preferences> Configure(Preferences input, CancellationToken ct)
    {
        if (input.Minimum > input.Maximum) throw new KnowledgeException(400, "Check the salary range.");
        var row = await db.SearchProfiles.SingleOrDefaultAsync(ct);
        if (row == null) { row = new() { OwnerId = Owner }; db.SearchProfiles.Add(row); }
        row.Settings = JsonSerializer.Serialize(input);
        await db.SaveChangesAsync(ct);
        return input;
    }
    public static RankedJob[] Rank(IEnumerable<Listing> rows, Preferences p, Dictionary<string, Guid> saved, string keyword = "")
    {
        static string[] Terms(string text) => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);
        var titles = Terms(p.Role);
        var skills = Terms(p.Skills).Select(t => (Term: t, Pattern: new Regex(@"(?<!\w)" + Regex.Escape(t) + @"(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))).ToArray();
        List<RankedJob> results = [];
        foreach (var job in rows)
        {
            var all = $"{job.Title} {job.Company} {job.Location} {job.Description}";
            if (!keyword.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => Has(all, w))
            || p.City != "" && !Has(job.Location, p.City) || p.Mode != "" && !job.Mode.Equals(p.Mode, StringComparison.OrdinalIgnoreCase)
            || p.Type != "" && !(p.Type == "Graduate" ? Has(job.Title, "Graduate") : job.Type == p.Type)
            || p.Days > 0 && job.Published < DateTimeOffset.UtcNow.AddDays(-p.Days)
            || p.Sponsorship && (job.Visa == "Restrictions stated" || p.ConfirmedOnly && job.Visa != "Offered")
            || job.Max < p.Minimum || job.Min > p.Maximum || p.ConfirmedOnly && (p.Minimum != null || p.Maximum != null) && job.Min == null) continue;
            var signals = titles.Where(t => Has(job.Title, t))
                .Concat(skills.Where(t => t.Pattern.IsMatch(all)).Select(t => t.Term))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            results.Add(new(job, signals, saved.TryGetValue(job.Url, out var id) ? id : null));
        }
        return results.OrderByDescending(r => r.Signals.Length).ThenByDescending(r => r.Job.Published).ToArray();
    }
    public async Task<Discovery> Find(string keyword, CancellationToken ct)
    {
        var settings = await db.SearchProfiles.Select(r => r.Settings).SingleOrDefaultAsync(ct);
        var p = settings == null ? new() : JsonSerializer.Deserialize<Preferences>(settings)!;
        var saved = await db.Jobs.Where(j => j.SourceUrl != null).ToDictionaryAsync(j => j.SourceUrl!, j => j.Id, ct);
        var local = await HiringService.Published(db, ct);
        Board board;
        try { board = await boards.Read(ct); }
        catch (KnowledgeException ex) when (ex.Status == 503 && local.Length > 0) { board = new([], DateTimeOffset.UtcNow, ["Ashby"]); }
        return new(p, Rank(local.Concat(board.Jobs), p, saved, keyword), board.Updated, board.Failed, ai.Models.Provider, ai.Models.Model, ai.Models.Available);
    }
    public async Task<Guid> Save(string key, CancellationToken ct)
    {
        var j = (await HiringService.Published(db, ct, Guid.Parse(key))).SingleOrDefault() ?? (await boards.Read(ct)).Jobs.SingleOrDefault(x => x.Key == key) ?? throw new KnowledgeException(404, "Listing expired.");
        var existing = await db.Jobs.SingleOrDefaultAsync(x => x.SourceUrl == j.Url, ct);
        if (existing != null) return existing.Id;
        var job = new JobPosting(Owner, j.Title, j.Company, j.Location, j.Description, j.Min, j.Max) { SourceUrl = j.Url };
        await jobs.Add(job, ct);
        return job.Id;
    }
    public async Task<RankedJob[]> Rerank(Semantic request, CancellationToken ct)
    {
        if (!request.Approval.Consent || request.Approval.Provider != ai.Models.Provider || request.Approval.Model != ai.Models.Model)
            throw new KnowledgeException(409, "Check the selected embedding provider.");
        var rows = (await Find("", ct)).Results.Where(r => request.Keys.Contains(r.Job.Key)).ToArray();
        if (rows.Length != request.Keys.Length) throw new KnowledgeException(409, "Refresh your shortlist.");
        var vectors = await ai.Embed([request.Query, .. rows.Select(r => r.Job.Title + " " + r.Job.Description[..Math.Min(1200, r.Job.Description.Length)])], ct);
        static double Dot(float[] a, float[] b) => a.Zip(b, (x, y) => (double)x * y).Sum();
        var q = vectors[0];
        return rows.Select((r, i) =>
        {
            var v = vectors[i + 1];
            return r with { Similarity = Math.Round(Dot(q, v) / Math.Sqrt(Dot(q, q) * Dot(v, v)), 4) };
        }).OrderByDescending(r => r.Similarity).ToArray();
    }
}
