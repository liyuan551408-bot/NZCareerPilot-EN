using NZCareerPilot.Domain.Jobs;

namespace NZCareerPilot.Application.Jobs;

public sealed record JobRequest(string Title, string Company, string Location,
    string Description, decimal? SalaryMin = null, decimal? SalaryMax = null)
{
    public JobPosting ToPosting(Guid ownerId) =>
        new(ownerId, Title, Company, Location, Description, SalaryMin, SalaryMax);
}

public sealed record JobResponse(Guid Id, string Title, string Company, string Location,
    string Description, decimal? SalaryMin, decimal? SalaryMax, string SourceType,
    DateTimeOffset CreatedAt, string? SourceUrl = null)
{
    public static JobResponse From(JobPosting job) =>
        new(job.Id, job.Title, job.Company, job.Location, job.Description,
            job.SalaryMin, job.SalaryMax, job.SourceType, job.CreatedAt, job.SourceUrl);
}

public interface ICurrentUser
{
    Guid? Id { get; }
}

public sealed class JobService(IJobRepository jobs, ICurrentUser user)
{
    public async Task<JobResponse> Create(JobRequest request, CancellationToken ct)
    {
        var job = request.ToPosting(user.Id ?? throw new UnauthorizedAccessException());
        await jobs.Add(job, ct);
        return JobResponse.From(job);
    }

    public async Task<JobResponse?> Get(Guid id, CancellationToken ct) =>
        await jobs.Find(id, ct) is { } job ? JobResponse.From(job) : null;

    public async Task<IEnumerable<JobResponse>> Search(string? keyword, string? location, CancellationToken ct) =>
        (await jobs.Search(keyword, location, ct)).Select(JobResponse.From);

    public async Task<JobResponse?> Update(Guid id, JobRequest request, CancellationToken ct)
    {
        if (await jobs.Find(id, ct) is not { } job)
            return null;

        var updated = job.Revise(request.ToPosting(job.OwnerId));
        return await jobs.Replace(updated, ct) ? JobResponse.From(updated) : null;
    }

    public Task<bool> Delete(Guid id, CancellationToken ct) => jobs.Delete(id, ct);
}
