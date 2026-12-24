using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Career;
using NZCareerPilot.Application.Matching;
using NZCareerPilot.Infrastructure;
using NZCareerPilot.Infrastructure.Jobs;
using NZCareerPilot.Infrastructure.Resumes;
using NZCareerPilot.Infrastructure.Knowledge;
using NZCareerPilot.Infrastructure.Matching;
using NZCareerPilot.Infrastructure.Agent;
using NZCareerPilot.Infrastructure.Career;

public sealed class AgentWorker(IServiceScopeFactory scopes, ILogger<AgentWorker> logger) : BackgroundService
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
                var lease = await AgentRuns.Claim(coordinator, ct);
                if (lease != null)
                {
                    var actor = new Actor(lease.Owner);
                    await using var db = new CareerDbContext(sp.GetRequiredService<DbContextOptions<CareerDbContext>>(), actor);
                    var ai = sp.GetRequiredService<KnowledgeAi>();
                    var library = new ResumeLibrary(db, actor);
                    var repo = new JobRepository(db);
                    var jobs = new JobService(repo, actor);
                    var kb = new KnowledgeStore(db, actor, library, ai, ai);
                    var matches = new MatchService(actor, jobs, library, kb, ai, new MatchAi(ai), sp.GetRequiredService<Scoring>());
                    var discovery = new DiscoveryService(db, actor, repo, sp.GetRequiredService<IBoards>(), ai);
                    var service = new AgentRuns(actor, kb, ai, new AgentMemory(actor, kb, ai), jobs, library, matches, discovery);
                    await service.Process(lease, ct);
                    continue;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("Agent worker interrupted ({Type}).", e.GetType().Name); }
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
    }
}
