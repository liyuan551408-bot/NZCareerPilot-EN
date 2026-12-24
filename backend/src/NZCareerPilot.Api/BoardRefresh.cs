using NZCareerPilot.Application.Career;
using NZCareerPilot.Application.Knowledge;

public sealed class BoardRefresh(IBoards boards, ILogger<BoardRefresh> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await boards.Read(stoppingToken); }
            catch (KnowledgeException) { logger.LogWarning("Job feeds unavailable. Retrying at the next refresh."); }
        }
    }
}
