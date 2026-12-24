using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Jobs;
using System.ComponentModel.DataAnnotations;

namespace NZCareerPilot.Application.Matching;

public sealed record Rights(bool? RightsToWork = null, bool? Sponsorship = null, bool? LimitedHours = null, DateTimeOffset? UpdatedAt = null);
public sealed record Consent(bool ConsentGiven, Guid VersionId, Guid IndexId, string SourceHash, string JobHash,
    string ProfileHash, string Provider, string Model, string GenerationModel, int Dimensions, Guid? LetterFor = null);
public sealed record PreviewData(Consent Authorization, JobResponse Job, int Version, List<Chunk> Passages);
public sealed record Requirement(int Id, string Kind, string Term, string Quote, int Offset, bool Required);
public sealed record Analysis(string Title, string Company, string Location, string JobType, List<Requirement> Requirements);
public sealed record Decision(int Requirement, string Status, Hit? Evidence, string Reason, string Focus = "Example");
public sealed record Dimension(string Name, int Weight, decimal? Score);
public sealed record Gap(int Requirement, string Priority, string Action, string[] Steps);
public sealed record Advice(string Recommendation, string[] Improvements, string[] Questions, int[] Projects);
public sealed record Result(Analysis Job, List<Dimension> Dimensions, decimal? Score, string Eligibility,
    List<Decision> Decisions, List<Gap> Gaps, Advice Advice, Weights Rules);
public sealed record Report(Guid Id, Guid JobId, string Title, int Version, string Status, DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt, Consent Authorization, string? Error, Result? Result);
public sealed record Summary(Guid Id, Guid JobId, string Title, int Version, string Status, DateTimeOffset CreatedAt,
    decimal? Score, string? Recommendation);
public sealed record Letter(Guid Id, string Content, int[] Citations, DateTimeOffset UpdatedAt);
public sealed record EditLetter([Required, MaxLength(6000)] string Content);
public sealed record Weights
{
    public int TechnicalSkills { get; init; } = 40;
    public int WorkExperience { get; init; } = 25;
    public int ProjectExperience { get; init; } = 20;
    public int Education { get; init; } = 15;
    public decimal RequiredSkillWeight { get; init; } = .8m;
    public decimal Partial { get; init; } = .6m;
    public decimal Transferable { get; init; } = .3m;
    public string ScoringVersion { get; init; } = "1.0";
}

public interface IJobAnalysisService
{
    Task<Analysis> AnalyzeJob(Guid job, Consent approval, CancellationToken ct);
}
public interface IResumeMatchingService
{
    Task<Guid> MatchResume(Guid job, Consent approval, CancellationToken ct);
}
public interface ISkillGapService
{
    List<Gap> AnalyzeSkillGap(Analysis analysis, List<Decision> decisions);
}
public interface IJobRecommendationService
{
    Task<List<Summary>> RecommendJobs(Guid? version, CancellationToken ct);
}
public interface ICoverLetterService
{
    Task<Letter> GenerateCoverLetter(Guid report, Consent approval, CancellationToken ct);
}

