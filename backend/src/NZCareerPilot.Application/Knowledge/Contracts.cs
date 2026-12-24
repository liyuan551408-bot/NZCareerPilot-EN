using System.ComponentModel.DataAnnotations;

namespace NZCareerPilot.Application.Knowledge;

public sealed record Models(string Provider, string Model, int Dimensions, string GenerationModel, bool Available);
public sealed record Permission(bool Consent, string Provider, string Model, int Dimensions, string SourceHash,
    string? GenerationModel = null, Guid? IndexId = null, bool Rebuild = false,
    [MaxLength(500)] string? Question = null, [Range(1,10)] int TopK = 5);
public sealed record Chunk(int Sequence, string Section, string Source, int Line, int Start, string Text)
{
    public int End => Start + Text.Length;
}
public sealed record Preview(string SourceHash, IReadOnlyList<Chunk> Chunks);
public sealed record Hit(Chunk Chunk, double Score);
public sealed record Answer(string Text, int[] Citations, List<Hit> Sources);
public sealed record Job(Guid Id, string Status, int Total, int Completed, bool Compatible);
public sealed record KnowledgeState(Job? Latest, Guid? ActiveId);
public sealed class KnowledgeException(int status, string message, bool transient = false) : Exception(message)
{
    public int Status => status;
    public bool Transient => transient;
}

public interface IEmbeddingService
{
    Models Models { get; }
    Task<float[][]> Embed(string[] texts, CancellationToken ct);
}
public interface IEvidenceSelector
{
    Task<int[]> Select(string question, IReadOnlyList<Hit> sources, CancellationToken ct);
}
public interface IResumeKnowledgeSearch
{
    Task<List<Hit>> SearchResumeKnowledge(Guid version, Permission permission, CancellationToken ct);
    Task<List<Chunk>> GetResumeSkills(Guid version, CancellationToken ct);
    Task<List<Chunk>> GetProjectExperience(Guid version, CancellationToken ct);
    Task<List<Chunk>> GetWorkExperience(Guid version, CancellationToken ct);
    Task<Answer> Ask(Guid version, Permission permission, CancellationToken ct);
}

