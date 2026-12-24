using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NZCareerPilot.Application.Agent;
using NZCareerPilot.Application.Knowledge;

namespace NZCareerPilot.Api.Controllers;

[Authorize, ApiController, Route("api/v1/agent")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AgentController(ICareerAgent service) : ControllerBase
{
    private async Task<IActionResult> Run<T>(Task<T> operation)
    {
        try { return Ok(await operation); }
        catch (KnowledgeException e) { return Problem(statusCode: e.Status, detail: e.Message); }
    }

    [HttpGet("threads")]
    public Task<IActionResult> Threads(CancellationToken ct) => Run(service.List(ct));

    [HttpGet("threads/{id:guid}")]
    public Task<IActionResult> Read(Guid id, CancellationToken ct) => Run(service.Read(id, ct));

    [HttpDelete("threads/{id:guid}")]
    public Task<IActionResult> Delete(Guid id, CancellationToken ct) => Run(service.Delete(id, ct));

    [HttpPost("turns"), EnableRateLimiting("cv-ai")]
    public async Task<IActionResult> Send(ChatRequest request, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(100));
        try { return await Run(service.Send(request, limit.Token)); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { return Problem(statusCode: 504, detail: "The planner timed out. Please try a shorter request."); }
    }
}
