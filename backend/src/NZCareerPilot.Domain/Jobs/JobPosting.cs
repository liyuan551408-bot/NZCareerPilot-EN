namespace NZCareerPilot.Domain.Jobs;

public sealed record JobPosting
{
    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid OwnerId { get; }
    public DateTimeOffset CreatedAt { get; private init; } = DateTimeOffset.UtcNow;
    public string? SourceUrl { get; init; }
    public string SourceType => SourceUrl == null ? "Manual" : SourceUrl.StartsWith("/opportunities/")?"CareerPilot":"Ashby";
    public string Title { get; }
    public string Company { get; }
    public string Location { get; }
    public string Description { get; }
    public decimal? SalaryMin { get; }
    public decimal? SalaryMax { get; }

    public JobPosting(Guid ownerId, string title, string company, string location, string description,
        decimal? salaryMin = null, decimal? salaryMax = null)
    {
        if (ownerId == Guid.Empty)
            throw new ArgumentException("Owner is required.", nameof(ownerId));
        OwnerId = ownerId;
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(company);
        ArgumentException.ThrowIfNullOrWhiteSpace(location);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (salaryMin < 0 || salaryMax < 0)
            throw new ArgumentException("Salary cannot be negative.");
        if (salaryMin > salaryMax)
            throw new ArgumentException("Minimum salary cannot exceed maximum salary.");

        Title = title.Trim();
        Company = company.Trim();
        Location = location.Trim();
        Description = description.Trim();
        SalaryMin = salaryMin;
        SalaryMax = salaryMax;
    }

    public JobPosting Revise(JobPosting changes)
    {
        if (changes.OwnerId != OwnerId)
            throw new InvalidOperationException("Cannot transfer a posting.");
        return changes with { Id = Id, CreatedAt = CreatedAt, SourceUrl = SourceUrl };
    }
}
