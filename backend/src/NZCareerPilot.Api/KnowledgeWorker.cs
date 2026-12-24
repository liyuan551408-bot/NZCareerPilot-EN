using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Infrastructure;
using NZCareerPilot.Infrastructure.Knowledge;

public sealed class KnowledgeWorker(IServiceScopeFactory scopes, ILogger<KnowledgeWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var services = scope.ServiceProvider;
                var db = services.GetRequiredService<CareerDbContext>();
                if (!db.Database.IsNpgsql() || string.IsNullOrEmpty(db.Database.GetConnectionString())) return;
                if (await services.GetRequiredService<KnowledgeStore>().ProcessNext(ct)) continue;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception e)
            {
                log.LogWarning("Knowledge worker interrupted ({Type}). Will retry.", e.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
    }
}
