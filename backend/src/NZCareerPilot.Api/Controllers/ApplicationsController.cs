using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Domain.Jobs;

namespace NZCareerPilot.Api.Controllers;

public sealed record StatusRequest(string Status);

[ApiController, Authorize, Route("api/v1")]
public sealed class ApplicationsController(IApplicationTracker tracker) : ControllerBase
{
    [HttpGet("applications")]
    public Task<List<ApplicationView>> List(CancellationToken ct) => tracker.List(ct);

    [HttpGet("activities")]
    public Task<List<ActivityView>> Recent(CancellationToken ct) => tracker.Recent(ct);

    [HttpPatch("applications/{jobId:guid}/status")]
    public async Task<ActionResult<ApplicationView>> Change(Guid jobId, StatusRequest request, CancellationToken ct)
    {
        if (!Enum.TryParse<ApplicationStage>(request.Status, out var stage)
            || !Enum.IsDefined(stage) || request.Status != stage.ToString())
            return Problem(statusCode: 400, detail: "Unknown application status.");
        try
        {
            var updated = await tracker.Change(jobId, stage, ct);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Problem(statusCode: 409, detail: "This application has changed. Reload and try again.");
        }
    }
}
