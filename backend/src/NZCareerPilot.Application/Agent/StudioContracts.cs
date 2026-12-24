using System.ComponentModel.DataAnnotations;
namespace NZCareerPilot.Application.Agent;

public record MemoryNote(Guid Id, string Text, string Provider, string Model, int Dimensions, DateTimeOffset Created, double? Similarity);
public record MemoryRequest([Required, MaxLength(1200)] string Text, bool Consent, string Provider, string Model, int Dimensions);
public record Mission([Required, MaxLength(1200)] string Goal, bool Consent, string Provider, string Model,
    Guid? JobId, Guid? VersionId, [MaxLength(3)] Guid[]? MemoryIds = null, [Range(1, 7)] int Cycles = 1);
public record WorkStep(string Tool, int Position = 1, string Query = "");
public record Handoff(string Agent, WorkStep Step, AgentAction Action, bool Acknowledged = false, string? Guidance = null);
public record Review(string Verdict, string Reason, WorkStep? Repair);
public record Cycle(DateTimeOffset Finished, Handoff[] Log, Review[] Reviews);
public record Progress(Mission Request, WorkStep[] Plan, Handoff[] Log, Review[] Reviews, string? Error = null, Cycle[]? Past = null, DateTimeOffset? NextAt = null);
public record AgentRun(Guid Id, string State, int Revision, DateTimeOffset Updated, Progress Data);
public record RunControl(string Action, int Revision, Guid? JobId = null, Guid? VersionId = null);
public record Lease(Guid Id, Guid Owner, Guid Token, int Attempt);
