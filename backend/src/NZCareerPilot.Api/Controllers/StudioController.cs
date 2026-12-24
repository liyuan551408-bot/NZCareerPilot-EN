using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NZCareerPilot.Application.Agent;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Infrastructure.Agent;
using NZCareerPilot.Infrastructure.Knowledge;
namespace NZCareerPilot.Api.Controllers;

[Authorize, ApiController, Route("api/v1/agent")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StudioController(AgentMemory memory, AgentRuns runs, KnowledgeAi ai) : ControllerBase
{
    private async Task<IActionResult> Run<T>(Task<T> operation)
    {
        try { return Ok(await operation); }
        catch (KnowledgeException e) { return Problem(statusCode: e.Status, detail: e.Message); }
    }
    [HttpGet("studio")]
    public IActionResult Settings() => Ok(ai.Models);
    [HttpGet("memory")]
    public Task<IActionResult> Memories(CancellationToken ct) => Run(memory.List(ct));
    [HttpPost("memory"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Save(MemoryRequest request, CancellationToken ct) => Run(memory.Save(request, ct));
    [HttpPost("memory/search"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Search(MemoryRequest request, CancellationToken ct) => Run(memory.Recall(request, ct));
    [HttpPost("memory/extract"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Extract(MemoryRequest request, CancellationToken ct) => Run(memory.Extract(request, ct));
    [HttpDelete("memory/{id:guid}")]
    public Task<IActionResult> Forget(Guid id, CancellationToken ct) => Run(memory.Remove(id, ct));
    [HttpGet("runs")]
    public Task<IActionResult> List(CancellationToken ct) => Run(runs.List(ct));
    [HttpPost("runs"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Start(Mission input, CancellationToken ct) => Run(runs.Start(input, ct));
    [HttpPost("runs/{id:guid}/cancel")]
    public Task<IActionResult> Cancel(Guid id, CancellationToken ct) => Run(runs.Control(id, new("cancel", 0), ct));
    [HttpPost("runs/{id:guid}"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Change(Guid id, RunControl request, CancellationToken ct) => Run(runs.Control(id, request, ct));
    [HttpDelete("runs/{id:guid}")]
    public Task<IActionResult> Delete(Guid id, CancellationToken ct) => Run(runs.Remove(id, ct));
}
