using NZCareerPilot.Domain.Jobs;

namespace NZCareerPilot.Application.Jobs;

public sealed record ApplicationView(Guid JobId, string Status, DateTimeOffset UpdatedAt);
public sealed record ActivityView(Guid Id, Guid JobId, string Status, DateTimeOffset OccurredAt);
public interface IApplicationTracker
{
    Task<List<ApplicationView>> List(CancellationToken ct);
    Task<List<ActivityView>> Recent(CancellationToken ct);
    Task<ApplicationView?> Change(Guid jobId, ApplicationStage stage, CancellationToken ct);
}
