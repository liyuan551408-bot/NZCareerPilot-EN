namespace NZCareerPilot.Domain.Hiring;

public sealed class Company
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OwnerId { get; init; }
    public string Name { get; set; } = "";
    public string Website { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public string Reason { get; set; } = "";
    public int Revision { get; set; }
}
public sealed class Opening
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; init; }
    public string Title { get; set; } = "";
    public string Location { get; set; } = "";
    public string Description { get; set; } = "";
    public string Mode { get; set; } = "";
    public string Type { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public string Reason { get; set; } = "";
    public DateTimeOffset Updated { get; set; } = DateTimeOffset.UtcNow;
    public int Revision { get; set; }
}
public sealed class Submission
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OpeningId { get; init; }
    public Guid ApplicantId { get; init; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Message { get; set; } = "";
    public string Resume { get; set; } = "";
    public string Status { get; set; } = "Applied";
    public DateTimeOffset Updated { get; set; } = DateTimeOffset.UtcNow;
    public int Revision { get; set; }
}
public sealed class Moderation
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid Actor { get; init; }
    public Guid Subject { get; init; }
    public string Kind { get; init; } = "";
    public string Name { get; init; } = "";
    public string Action { get; init; } = "";
    public string Reason { get; init; } = "";
    public DateTimeOffset Created { get; init; } = DateTimeOffset.UtcNow;
}
