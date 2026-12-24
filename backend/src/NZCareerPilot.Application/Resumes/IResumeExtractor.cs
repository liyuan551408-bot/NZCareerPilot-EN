namespace NZCareerPilot.Application.Resumes;

public interface IResumeExtractor
{
    string Provider { get; }
    string Model { get; }
    bool Available { get; }
    Task<ResumeReview> Extract(string originalText, CancellationToken ct);
}

public sealed class ExtractionException(string message) : Exception(message);

