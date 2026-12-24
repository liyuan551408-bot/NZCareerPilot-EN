using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Infrastructure.Knowledge;

namespace NZCareerPilot.Api.Controllers;

[ApiController, Authorize, Route("api/v1")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class KnowledgeController(KnowledgeStore store, IEmbeddingService ai, IResumeKnowledgeSearch search) : ControllerBase
{
    private const string Cv = "resume-versions/{id:guid}/";
    private const string Job = "indexing-jobs/{id:guid}";

    private async Task<IActionResult> Run<T>(Task<T> result)
    {
        try { return Ok(await result); }
        catch (KnowledgeException e) { return Problem(statusCode: e.Status, detail: e.Message); }
    }

    [HttpGet("knowledge/providers")]
    public IActionResult Providers() => Ok(ai.Models);
    [HttpGet(Cv + "knowledge")]
    public Task<IActionResult> State(Guid id, CancellationToken ct) => Run(store.State(id, ct));
    [HttpGet(Cv + "chunks/preview")]
    public Task<IActionResult> Preview(Guid id, CancellationToken ct) => Run(store.Preview(id, ct));
    [HttpGet(Cv + "chunks")]
    public Task<IActionResult> Chunks(Guid id, CancellationToken ct) => Run(store.Chunks(id, ct));
    [HttpPost(Cv + "indexing"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Build(Guid id, Permission permission, CancellationToken ct) => Run(store.Build(id, permission, ct));
    [HttpDelete(Cv + "knowledge")]
    public Task<IActionResult> Remove(Guid id, CancellationToken ct) => Run(store.Remove(id, ct));
    [HttpPost(Cv + "search"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Search(Guid id, Permission permission, CancellationToken ct) =>
        Run(search.SearchResumeKnowledge(id, permission, ct));
    [HttpPost(Cv + "ask"), EnableRateLimiting("cv-ai")]
    public Task<IActionResult> Ask(Guid id, Permission permission, CancellationToken ct) => Run(search.Ask(id, permission, ct));
    [HttpGet(Job)]
    public Task<IActionResult> Get(Guid id, CancellationToken ct) => Run(store.GetJob(id, ct));
    [HttpPost(Job + "/cancel")]
    public Task<IActionResult> Cancel(Guid id, CancellationToken ct) => Run(store.Cancel(id, ct));
    [HttpPost(Job + "/retry"), EnableRateLimiting("cv-ai")]
    public async Task<IActionResult> Retry(Guid id, Permission permission, CancellationToken ct)
    {
        try { return await Run(store.Retry(id, permission, ct)); }
        catch (KnowledgeException e) { return Problem(statusCode: e.Status, detail: e.Message); }
    }
}
