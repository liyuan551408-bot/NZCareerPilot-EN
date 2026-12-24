using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NZCareerPilot.Application.Resumes;

namespace NZCareerPilot.Api.Controllers;

public sealed record ExtractionRequest(bool Consent, string? Provider, string? Model);

[ApiController, Authorize, Route("api/v1/resume-versions")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ResumeExtractionController(IResumeLibrary library, IResumeExtractor extractor) : ControllerBase
{
    [HttpGet("parsing")]
    public IActionResult Availability() => Ok(new { available = extractor.Available, extractor.Provider, extractor.Model });

    [HttpPost("{id:guid}/parsing"), EnableRateLimiting("cv-ai")]
    public async Task<IActionResult> Preview(Guid id, ExtractionRequest request, CancellationToken ct)
    {
        if (!request.Consent) return Problem(statusCode: 400, detail: "Confirm sharing this version first.");
        if (request.Provider != extractor.Provider || request.Model != extractor.Model)
            return Problem(statusCode: 409, detail: "The AI configuration changed. Reopen AI review to confirm the new destination.");
        var version = await library.Get(id, ct);
        if (version is null) return NotFound();
        if (!extractor.Available) return Problem(statusCode: 503, detail: "AI review is not configured.");
        if (version.OriginalText.Length > 30000)
            return Problem(statusCode: 422, detail: "AI review supports up to 30,000 characters. Use manual review for this CV.");
        try
        {
            return Ok(await extractor.Extract(version.OriginalText, ct));
        }
        catch (ExtractionException e) { return Problem(statusCode: 502, detail: e.Message); }
        catch (HttpRequestException) { return Problem(statusCode: 502, detail: $"Unable to reach {extractor.Provider}."); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Problem(statusCode: 504, detail: "AI review timed out. Your CV has not changed.");
        }
    }
}
