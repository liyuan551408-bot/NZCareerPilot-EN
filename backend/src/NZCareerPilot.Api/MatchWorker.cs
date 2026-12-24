using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Matching;
using NZCareerPilot.Infrastructure;
using NZCareerPilot.Infrastructure.Jobs;
using NZCareerPilot.Infrastructure.Resumes;
using NZCareerPilot.Infrastructure.Knowledge;
using NZCareerPilot.Infrastructure.Matching;

public sealed class MatchWorker(IServiceScopeFactory scopes, ILogger<MatchWorker> log) : BackgroundService
{
    private sealed record Actor(Guid? Id) : ICurrentUser;
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var sp = scope.ServiceProvider;
                var coordinator = sp.GetRequiredService<CareerDbContext>();
                if (!coordinator.Database.IsNpgsql() || string.IsNullOrEmpty(coordinator.Database.GetConnectionString())) return;
                var work = await MatchService.Claim(coordinator, ct);
                if (work != null)
                {
                    var actor = new Actor(work.Owner);
                    await using var db = new CareerDbContext(sp.GetRequiredService<DbContextOptions<CareerDbContext>>(), actor);
                    var library = new ResumeLibrary(db, actor);
                    var ai = sp.GetRequiredService<KnowledgeAi>();
                    var service = new MatchService(actor, new JobService(new JobRepository(db), actor), library,
                        new KnowledgeStore(db, actor, library, ai, ai), ai, new MatchAi(ai), sp.GetRequiredService<Scoring>());
                    await service.Run(work, ct);
                    continue;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception e) { log.LogWarning("Match worker interrupted ({Type}).", e.GetType().Name); }
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
    }
}
