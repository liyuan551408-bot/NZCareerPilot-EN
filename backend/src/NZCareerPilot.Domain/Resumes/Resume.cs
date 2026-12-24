namespace NZCareerPilot.Domain.Resumes;

public sealed class Resume
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OwnerId { get; init; }
    public required string Name { get; init; }
    public int LatestVersion { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<ResumeVersion> Versions { get; } = [];
}

public sealed class ResumeVersion
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ResumeId { get; init; }
    public int Number { get; init; }
    public required string FileName { get; init; }
    public required string OriginalText { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAt { get; set; }
    public string Education { get; set; } = "";
    public string Experience { get; set; } = "";
    public string Projects { get; set; } = "";
    public string Skills { get; set; } = "";
}
