using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Career;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Infrastructure.Career;

namespace NZCareerPilot.Api.Controllers;

[Authorize, ApiController, Route("api/v1/career")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CareerController(DiscoveryService discover, Coach coach, Workflow work) : ControllerBase
{
    private async Task<IActionResult> Run<T>(Task<T> action)
    {
        try { return Ok(await action); }
        catch (KnowledgeException e) { return Problem(statusCode: e.Status, detail: e.Message); }
        catch (DbUpdateConcurrencyException) { return Problem(statusCode: 409, detail: "Record changed. Reload to continue."); }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: "23505" or "23503" })
        {
            return Problem(statusCode: 409, detail: "The record changed or already exists. Refresh to continue.");
        }
    }
    [HttpGet("discover")]
    public Task<IActionResult> Find(CancellationToken ct) => Run(discover.Find("", ct));
    [HttpPut("preferences")]
    public Task<IActionResult> Preferences(Preferences input, CancellationToken ct) => Run(discover.Configure(input, ct));
    [HttpPost("discover/{id:guid}")]
    public Task<IActionResult> Save(Guid id, CancellationToken ct) => Run(discover.Save(id.ToString(), ct));
    [HttpPost("semantic"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Rank(Semantic input, CancellationToken ct) => Run(discover.Rerank(input, ct));
    [HttpGet("practice/{job:guid}")]
    public Task<IActionResult> History(Guid job, CancellationToken ct) => Run(coach.History(job, ct));
    [HttpPost("practice/{job:guid}")]
    public Task<IActionResult> Start(Guid job, Guid? report, CancellationToken ct) => Run(coach.Start(job, report, ct));
    [HttpPost("practice/{id:guid}/answer"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Respond(Guid id, PracticeAnswer input, CancellationToken ct) => Run(coach.Respond(id, input, ct));
    [HttpDelete("practice/{id:guid}")]
    public Task<IActionResult> Remove(Guid id, CancellationToken ct) => Run(coach.Remove(id, ct));
    [HttpGet("plans")]
    public Task<IActionResult> Plans(CancellationToken ct) => Run(work.List(ct));
    [HttpPatch("plans/{job:guid}")]
    public Task<IActionResult> Change(Guid job, Change input, CancellationToken ct) => Run(work.Update(job, input, ct));
}
