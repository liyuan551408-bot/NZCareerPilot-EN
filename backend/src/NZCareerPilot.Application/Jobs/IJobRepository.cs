using NZCareerPilot.Domain.Jobs;

namespace NZCareerPilot.Application.Jobs;

public interface IJobRepository
{
    Task Add(JobPosting job, CancellationToken ct);
    Task<JobPosting?> Find(Guid id, CancellationToken ct);
    Task<List<JobPosting>> Search(string? keyword, string? location, CancellationToken ct);
    Task<bool> Replace(JobPosting job, CancellationToken ct);
    Task<bool> Delete(Guid id, CancellationToken ct);
}
