using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using NZCareerPilot.Application.Jobs;

namespace NZCareerPilot.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/jobs")]
public sealed class JobsController(JobService service) : ControllerBase
{
    [HttpGet]
    public Task<IEnumerable<JobResponse>> Search([FromQuery] string? keyword, [FromQuery] string? location, CancellationToken ct)
        => service.Search(keyword, location, ct);

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<JobResponse>> Get(Guid id, CancellationToken ct) =>
        await service.Get(id, ct) is { } job ? Ok(job) : NotFound();

    [HttpPost]
    public async Task<ActionResult<JobResponse>> Create(JobRequest request, CancellationToken ct)
    {
        try
        {
            var job = await service.Create(request, ct);
            return CreatedAtAction(nameof(Get), new { job.Id }, job);
        }
        catch (ArgumentException error)
        {
            return Problem(statusCode: 400, detail: error.Message);
        }
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<JobResponse>> Update(Guid id, JobRequest request, CancellationToken ct)
    {
        try
        {
            return await service.Update(id, request, ct) is { } job ? Ok(job) : NotFound();
        }
        catch (ArgumentException error)
        {
            return Problem(statusCode: 400, detail: error.Message);
        }
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) => await service.Delete(id, ct) ? NoContent() : NotFound();
}

