using Microsoft.SemanticKernel;
using NZCareerPilot.Application.Agent;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Infrastructure.Knowledge;
using NZCareerPilot.Infrastructure.Matching;

namespace NZCareerPilot.Infrastructure.Agent;

// The planner has no tool that can approve sharing, mutate a job, submit or send a letter.
public sealed class CareerTools(JobService jobs, MatchService matches, KnowledgeStore kb, ChatRequest input, Turn[] history, NZCareerPilot.Infrastructure.Career.DiscoveryService? discover = null)
{
    private Target[] choices = history.SelectMany(t => t.Actions).LastOrDefault(a => a.Targets.Length > 0)?.Targets ?? [];
    private Target Selection(int position)
    {
        var prior = choices.ElementAtOrDefault(position - 1);
        if (input.JobId is Guid job && job != prior?.JobId)
            return new(job, null, input.VersionId);
        if (input.VersionId is Guid v && v != prior?.VersionId)
            return new(prior?.JobId, null, v);
        return prior ?? new();
    }
    private AgentAction Results(string name, Target[] rows)
    {
        choices = rows;
        return new(name, rows.Length == 0 ? "Empty" : "Ready", rows);
    }

    private async Task<AgentAction> Find(string name, string query, CancellationToken ct)
    {
        var rows = (await discover!.Find(query, ct)).Results.Where(r => r.SavedId == null).Take(10).ToArray();
        return Results(name, rows.Select(r => new Target(ListingKey: r.Job.Key)).ToArray());
    }
    [KernelFunction("SearchJobs")] public Task<AgentAction> SearchJobs(string query, CancellationToken ct) => Find("SearchJobs", query, ct);
    [KernelFunction("DiscoverJobs")] public Task<AgentAction> DiscoverJobs(string query, CancellationToken ct) => Find("DiscoverJobs", query, ct);
    [KernelFunction("FilterJobs")] public Task<AgentAction> FilterJobs(string query, CancellationToken ct) => Find("FilterJobs", query, ct);
    [KernelFunction("RecommendNewJobs")] public Task<AgentAction> RecommendNewJobs(string query, CancellationToken ct) => Find("RecommendNewJobs", query, ct);
    private AgentAction Listing(string name, int position)
    {
        var target = choices.ElementAtOrDefault(position - 1);
        return target?.ListingKey == null ? new(name, "Empty", []) : new(name, name == "SaveJob" ? "ConfirmSave" : "Ready", [target]);
    }
    [KernelFunction("GetJobDetails")] public AgentAction Details(int position) => Listing("GetJobDetails", position);
    [KernelFunction("SaveJob")] public AgentAction SaveJob(int position) => Listing("SaveJob", position);
    [KernelFunction("GetSavedJobs")]
    public async Task<AgentAction> Saved(CancellationToken ct)
    {
        var rows = await jobs.Search(null, null, ct);
        return Results("GetSavedJobs", rows.Take(10).Select(j => new Target(j.Id, null, input.VersionId)).ToArray());
    }

    [KernelFunction("RecommendJobs")]
    public async Task<AgentAction> Ranked(CancellationToken ct)
    {
        var rows = await matches.RecommendJobs(input.VersionId, ct);
        return Results("RecommendJobs", rows.Take(3).Select(r => new Target(r.JobId, r.Id, input.VersionId)).ToArray());
    }

    [KernelFunction("AnalyzeJob")]
    public async Task<AgentAction> Analyze(int position, CancellationToken ct)
    {
        var t = Selection(position);
        if (t.JobId is not Guid id || await jobs.Get(id, ct) == null) return new("AnalyzeJob", "SelectJob", []);
        return new("AnalyzeJob", await matches.Existing(id, ct) == null ? "Review" : "Ready", [t]);
    }

    [KernelFunction("MatchResume")]
    public async Task<AgentAction> Match(int position, CancellationToken ct)
    {
        var t = Selection(position);
        if (t.JobId is not Guid id || await jobs.Get(id, ct) == null) return new("MatchResume", "SelectJob", []);
        if (t.VersionId is not Guid version) return new("MatchResume", "SelectCV", [t]);
        return new("MatchResume", (await kb.State(version, ct)).ActiveId == null ? "Build" : "Review", [t]);
    }

    [KernelFunction("SearchResumeKnowledge")]
    public async Task<AgentAction> Search(int position, CancellationToken ct)
    {
        var t = Selection(position);
        if (t.VersionId is not Guid version) return new("SearchResumeKnowledge", "SelectCV", []);
        return new("SearchResumeKnowledge", (await kb.State(version, ct)).ActiveId == null ? "Build" : "Review", [t]);
    }

    [KernelFunction("AnalyzeSkillGap")]
    public Task<AgentAction> Gaps(int position, CancellationToken ct) => Report("AnalyzeSkillGap", position, ct);

    [KernelFunction("GenerateCoverLetter")]
    public Task<AgentAction> Draft(int position, CancellationToken ct) => Report("GenerateCoverLetter", position, ct);

    private async Task<AgentAction> Report(string name, int position, CancellationToken ct)
    {
        var t = Selection(position);
        if (t.JobId is not Guid id || await jobs.Get(id, ct) == null) return new(name, "SelectJob", []);
        var reports = await matches.History(id, t.VersionId, ct);
        var report = reports.FirstOrDefault(r => r.Status == "Completed" && (t.ReportId == null || r.Id == t.ReportId));
        if (report == null) return new(name, "NeedMatch", [t]);
        var saved = await matches.Get(report.Id, ct);
        if (saved.Status != "Completed" || saved.Result == null) return new(name, "NeedMatch", [t]);
        var state = name == "AnalyzeSkillGap" ? "Ready" : saved.Result.Decisions.Any(d => d.Status == "Matched" && d.Evidence != null) ? "Review" : "NoEvidence";
        return new(name, state, [new(id, report.Id, saved.Authorization.VersionId)]);
    }
}
