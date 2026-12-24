using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Resumes;

namespace NZCareerPilot.Api.Controllers;

[ApiController, Authorize, Route("api/v1")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ResumesController(IResumeLibrary library) : ControllerBase
{
    private const int MaxBytes = 5 * 1024 * 1024;

    [HttpGet("resumes")]
    public Task<List<ResumeSummary>> List(CancellationToken ct) => library.List(ct);

    [HttpGet("resumes/{id:guid}/versions")]
    public async Task<IActionResult> History(Guid id, CancellationToken ct) =>
        await library.History(id, ct) is { } versions ? Ok(versions) : NotFound();

    [HttpGet("resume-versions/{id:guid}")]
    public async Task<IActionResult> Version(Guid id, CancellationToken ct) =>
        await library.Get(id, ct) is { } version ? Ok(version) : NotFound();

    [HttpPost("resumes")]
    [HttpPost("resumes/{id:guid}/versions")]
    [RequestSizeLimit(MaxBytes + 65536)]
    public async Task<IActionResult> Upload([FromRoute] Guid? id, IFormFile file, CancellationToken ct)
    {
        var name = Path.GetFileName(file.FileName.Replace('\\', '/')).Trim();
        if (file.Length is 0 or > MaxBytes || name.Length > 180 ||
            string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(name)) || name.Any(char.IsControl))
            return Problem(statusCode: 400, detail: "Choose a non-empty file up to 5 MB with a valid file name.");
        try
        {
            using var stream = file.OpenReadStream();
            var version = await library.Upload(id, name, stream, ct);
            if (version is null) return NotFound();
            return CreatedAtAction(nameof(Version), new { id = version.Id }, version);
        }
        catch (InvalidDataException e)
        {
            return Problem(statusCode: 422, detail: e.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict();
        }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            return Conflict();
        }
    }

    [HttpPut("resume-versions/{id:guid}/review")]
    public async Task<IActionResult> Review(Guid id, ResumeReview input, CancellationToken ct)
    {
        try
        {
            return await library.Review(id, input, ct) is { } version ? Ok(version) : NotFound();
        }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
    }

    [HttpDelete("resumes/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        try { return await library.Delete(id, ct) ? NoContent() : NotFound(); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
    }
}
