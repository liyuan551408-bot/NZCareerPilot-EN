using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Matching;
using NZCareerPilot.Infrastructure.Matching;

namespace NZCareerPilot.Api.Controllers;

[Authorize, ApiController, Route("api/v1")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MatchesController(MatchService service) : ControllerBase
{
    private const string Job = "jobs/{id:guid}/";
    private const string Report = "matches/{id:guid}";
    private async Task<IActionResult> Run<T>(Task<T> operation)
    {
        try
        {
            var value = await operation;
            if (value is null || value is int count && count == 0) return NotFound();
            return Ok(value);
        }
        catch (KnowledgeException e) { return Problem(statusCode: e.Status, detail: e.Message); }
    }
    public sealed record SelectVersion(Guid VersionId);
    [HttpPost(Job + "matches/preview")]
    public Task<IActionResult> Preview(Guid id, SelectVersion input, CancellationToken ct) => Run(service.Preview(id, input.VersionId, ct));
    [HttpGet(Job + "analysis/preview")]
    public Task<IActionResult> JobPreview(Guid id, CancellationToken ct) => Run(service.PreviewJob(id, ct));
    [HttpGet(Job + "analysis")]
    public Task<IActionResult> Analysis(Guid id, CancellationToken ct) => Run(service.Existing(id, ct));
    [HttpPost(Job + "analysis"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Parse(Guid id, Consent input, CancellationToken ct) => Run(service.AnalyzeJob(id, input, ct));
    [HttpPost(Job + "matches"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Start(Guid id, Consent input, CancellationToken ct) => Run(service.MatchResume(id, input, ct));
    [HttpGet(Job + "matches")]
    public Task<IActionResult> History(Guid id, CancellationToken ct) => Run(service.History(id, null, ct));
    [HttpGet(Report)]
    public Task<IActionResult> Read(Guid id, CancellationToken ct) => Run(service.Get(id, ct));
    [HttpDelete(Report)]
    public Task<IActionResult> Delete(Guid id, CancellationToken ct) => Run(service.Remove(id, ct));
    [HttpPost(Report + "/cancel")]
    public Task<IActionResult> Cancel(Guid id, CancellationToken ct) => Run(service.Cancel(id, ct));
    [HttpGet(Report + "/{part:regex(^(evidence|skill-gaps|recommendations|interview-questions)$)}")]
    public async Task<IActionResult> Detail(Guid id, string part, CancellationToken ct)
    {
        try
        {
            var result = (await service.Get(id, ct)).Result;
            if (result == null) return Conflict();
            return part switch
            {
                "evidence" => Ok(result.Decisions),
                "skill-gaps" => Ok(result.Gaps),
                "recommendations" => Ok(result.Advice),
                _ => Ok(result.Advice.Questions)
            };
        }
        catch (KnowledgeException e) { return Problem(statusCode: e.Status, detail: e.Message); }
    }
    [HttpGet("matches/recommended-jobs")]
    public Task<IActionResult> Suggestions(Guid? versionId, CancellationToken ct) => Run(service.RecommendJobs(versionId, ct));
    [HttpGet(Report + "/cover-letters")]
    public Task<IActionResult> Letters(Guid id, CancellationToken ct) => Run(service.Letters(id, ct));
    [HttpPost(Report + "/cover-letters"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Generate(Guid id, Consent input, CancellationToken ct) => Run(service.GenerateCoverLetter(id, input, ct));
    [HttpPut("cover-letters/{id:guid}")]
    public Task<IActionResult> Edit(Guid id, EditLetter input, CancellationToken ct) => Run(service.Edit(id, input, ct));
    [HttpDelete("cover-letters/{id:guid}")]
    public Task<IActionResult> DeleteDraft(Guid id, CancellationToken ct) => Run(service.DeleteLetter(id, ct));
    [HttpGet("profile/work-eligibility")]
    public Task<IActionResult> Profile(CancellationToken ct) => Run(service.Profile(ct));
    [HttpPut("profile/work-eligibility")]
    public Task<IActionResult> Update(Rights input, CancellationToken ct) => Run(service.UpdateProfile(input, ct));
}
