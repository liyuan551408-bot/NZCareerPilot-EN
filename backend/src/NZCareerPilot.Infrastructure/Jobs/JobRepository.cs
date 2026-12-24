using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Domain.Jobs;

namespace NZCareerPilot.Infrastructure.Jobs;

public sealed class JobRepository(CareerDbContext db) : IJobRepository
{
    public async Task Add(JobPosting job, CancellationToken ct)
    {
        db.Jobs.Add(job);
        db.Applications.Add(new JobApplication { JobId = job.Id, UpdatedAt = job.CreatedAt });
        db.Activities.Add(new ApplicationActivity { JobId = job.Id, OccurredAt = job.CreatedAt });
        await db.SaveChangesAsync(ct);
    }

    public Task<JobPosting?> Find(Guid id, CancellationToken ct) =>
        db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == id, ct);

    public Task<List<JobPosting>> Search(string? keyword, string? location, CancellationToken ct)
    {
        var query = db.Jobs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim().ToLowerInvariant();
            query = query.Where(j => j.Title.ToLower().Contains(term)
                || j.Company.ToLower().Contains(term) || j.Description.ToLower().Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(location))
        {
            var city = location.Trim().ToLowerInvariant();
            query = query.Where(j => j.Location.ToLower().Contains(city));
        }
        return query.OrderByDescending(j => j.CreatedAt).ThenBy(j => j.Id).ToListAsync(ct);
    }

    public Task<bool> Replace(JobPosting job, CancellationToken ct)
    {
        db.Jobs.Update(job);
        return Save(ct);
    }

    public async Task<bool> Delete(Guid id, CancellationToken ct)
    {
        if (await Find(id, ct) is not { } job)
            return false;
        db.Jobs.Remove(job);
        return await Save(ct);
    }

    private async Task<bool> Save(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request deleted the row after we read it.
            return false;
        }
    }
}
