using System.ComponentModel.DataAnnotations;

namespace NZCareerPilot.Application.Agent;

public sealed record ChatRequest(
    Guid? ThreadId, [Range(0, 50)] int Revision,
    [Required, MaxLength(1200)] string Message,
    bool Consent, string Provider, string Model,
    Guid? JobId = null, Guid? VersionId = null, [MaxLength(3)] Guid[]? MemoryIds = null);
public sealed record Conversation(Guid Id, string Title, string Provider, string Model, int Revision, DateTimeOffset UpdatedAt);
public sealed record Target(Guid? JobId = null, Guid? ReportId = null, Guid? VersionId = null, string? ListingKey = null);
public sealed record AgentAction(string Tool, string State, Target[] Targets);
public sealed record Turn(int Ordinal, string Content, string Reply, AgentAction[] Actions, DateTimeOffset CreatedAt);
public sealed record Transcript(Conversation Thread, List<Turn> Turns);
public interface ICareerAgent
{
    Task<List<Conversation>> List(CancellationToken ct);
    Task<Transcript> Read(Guid thread, CancellationToken ct);
    Task<Transcript> Send(ChatRequest request, CancellationToken ct);
    Task<bool> Delete(Guid thread, CancellationToken ct);
}

