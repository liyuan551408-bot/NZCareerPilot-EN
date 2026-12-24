namespace NZCareerPilot.Domain.Jobs;

public sealed class SearchProfile
{
    public Guid OwnerId { get; init; }
    public string Settings { get; set; } = "{}";
}
public sealed class PracticeSession
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid JobId { get; init; }
    public DateTimeOffset Started { get; init; } = DateTimeOffset.UtcNow;
    public int Revision { get; set; }
    public string Rounds { get; set; } = "[]";
}
