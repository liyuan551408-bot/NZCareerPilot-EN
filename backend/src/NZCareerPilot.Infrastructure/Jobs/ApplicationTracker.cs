using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Domain.Jobs;

namespace NZCareerPilot.Infrastructure.Jobs;

public sealed class ApplicationTracker(CareerDbContext db) : IApplicationTracker
{
    public Task<List<ApplicationView>> List(CancellationToken ct) =>
        db.Applications.AsNoTracking()
            .Select(a => new ApplicationView(a.JobId, a.Stage.ToString(), a.UpdatedAt)).ToListAsync(ct);

    public Task<List<ActivityView>> Recent(CancellationToken ct) =>
        db.Activities.AsNoTracking().OrderByDescending(a => a.OccurredAt).Take(20)
            .Select(a => new ActivityView(a.Id, a.JobId, a.Stage.ToString(), a.OccurredAt)).ToListAsync(ct);

    public async Task<ApplicationView?> Change(Guid jobId, ApplicationStage stage, CancellationToken ct)
    {
        var application = await db.Applications.SingleOrDefaultAsync(a => a.JobId == jobId, ct);
        if (application is null) return null;
        if (application.Stage != stage)
        {
            application.Plan=null;
            application.Stage = stage;
            application.UpdatedAt = DateTimeOffset.UtcNow;
            db.Activities.Add(new ApplicationActivity
            {
                JobId = jobId, Stage = stage, OccurredAt = application.UpdatedAt
            });
            await db.SaveChangesAsync(ct);
        }
        return new(jobId, stage.ToString(), application.UpdatedAt);
    }
}
