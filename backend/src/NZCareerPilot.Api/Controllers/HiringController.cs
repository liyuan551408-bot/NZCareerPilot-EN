using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Hiring;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Infrastructure.Hiring;
using NZCareerPilot.Infrastructure;

namespace NZCareerPilot.Api.Controllers;

[Authorize, ApiController, Route("api/v1/portal")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class HiringController(HiringService service, CareerDbContext db) : ControllerBase
{
    private async Task<IActionResult> Run<T>(Func<Task<T>> action, CancellationToken ct)
    {
        try
        {
            await using var tx = db.Database.IsNpgsql() && db.Database.CurrentTransaction == null ?
                await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct) : null;
            var result = await action();
            if (tx != null) await tx.CommitAsync(ct);
            return Ok(result);
        }
        catch (KnowledgeException e) { return Problem(statusCode: e.Status, detail: e.Message); }
        catch (Exception e) when (e is DbUpdateConcurrencyException || (e.GetBaseException() is Npgsql.PostgresException { SqlState: "23505" or "23503" or "40001" or "40P01" }))
        {
            return Problem(statusCode: 409, detail: "This record changed or already exists. Please refresh.");
        }
    }
    [HttpGet("employer")] public Task<IActionResult> Company(CancellationToken ct) => Run(() => service.Employer(ct), ct);
    [HttpPost("employer")] public Task<IActionResult> Register(Enrol body, CancellationToken ct) => Run(() => service.Register(body, ct), ct);
    [HttpPost("employer/jobs")] public Task<IActionResult> Create(Vacancy body, CancellationToken ct) => Run(() => service.Submit(body, ct), ct);
    [HttpPost("employer/jobs/{id:guid}/close")] public Task<IActionResult> Close(Guid id, [FromQuery] int revision, CancellationToken ct) => Run(() => service.Close(id, revision, ct), ct);
    [HttpPost("employer/applications/{id:guid}")] public Task<IActionResult> Advance(Guid id, Decision body, CancellationToken ct) => Run(() => service.Advance(id, body, ct), ct);
    [HttpGet("admin")] public Task<IActionResult> Queue(CancellationToken ct) => Run(() => service.Moderation(ct), ct);
    [HttpPost("admin/{kind}/{id:guid}")] public Task<IActionResult> Review(string kind, Guid id, Decision body, CancellationToken ct) => Run(() => service.Review(kind, id, body, ct), ct);
    [HttpGet("jobs/{id:guid}")] public Task<IActionResult> Posting(Guid id, CancellationToken ct) => Run(() => service.Posting(id, ct), ct);
    [HttpPost("jobs/{id:guid}/apply")] public Task<IActionResult> Apply(Guid id, Apply body, CancellationToken ct) => Run(() => service.Send(id, body, ct), ct);
    [HttpGet("applications")] public Task<IActionResult> Sent(CancellationToken ct) => Run(() => service.Mine(ct), ct);
    [HttpPost("applications/{id:guid}/withdraw")] public Task<IActionResult> Withdraw(Guid id, [FromQuery] int revision, CancellationToken ct) => Run(() => service.Withdraw(id, revision, ct), ct);
}
