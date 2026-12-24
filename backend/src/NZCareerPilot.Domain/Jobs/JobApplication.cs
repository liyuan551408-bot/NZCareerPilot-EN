namespace NZCareerPilot.Domain.Jobs;

public enum ApplicationStage { Saved, Applied, Interview, Offer, Rejected, Withdrawn }

public sealed class JobApplication
{
    public Guid JobId { get; init; }
    public ApplicationStage Stage { get; set; }
    public string? Plan { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ApplicationActivity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid JobId { get; init; }
    public ApplicationStage Stage { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
}
