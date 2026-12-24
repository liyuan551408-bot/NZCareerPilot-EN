using System.ComponentModel.DataAnnotations;
using NZCareerPilot.Domain.Resumes;

namespace NZCareerPilot.Application.Resumes;

public sealed record ResumeSummary(Guid Id, string Name, int LatestVersion, DateTimeOffset UpdatedAt);
public sealed record VersionSummary(Guid Id, int Number, string FileName, DateTimeOffset CreatedAt, DateTimeOffset? ReviewedAt);
public sealed record ResumeReview(
    [MaxLength(100000)] string? Education, [MaxLength(100000)] string? Experience,
    [MaxLength(100000)] string? Projects, [MaxLength(100000)] string? Skills);

public interface IResumeLibrary
{
    Task<List<ResumeSummary>> List(CancellationToken ct);
    Task<List<VersionSummary>?> History(Guid id, CancellationToken ct);
    Task<ResumeVersion?> Get(Guid id, CancellationToken ct);
    Task<ResumeVersion?> Upload(Guid? id, string fileName, Stream content, CancellationToken ct);
    Task<ResumeVersion?> Review(Guid id, ResumeReview review, CancellationToken ct);
    Task<bool> Delete(Guid id, CancellationToken ct);
}

public static class ResumeParser
{
    // Map English and Chinese CV headings to the same review fields.
    private static readonly Dictionary<string, string> Headings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["education"]="education", ["qualifications"]="education", ["academic background"]="education",
        ["education & training"]="education", ["education and training"]="education", ["教育背景"]="education",
        ["experience"]="experience", ["work experience"]="experience", ["employment history"]="experience",
        ["professional experience"]="experience", ["work history"]="experience", ["工作经历"]="experience", ["实习经历"]="experience",
        ["projects"]="projects", ["personal projects"]="projects", ["selected projects"]="projects",
        ["project experience"]="projects", ["academic projects"]="projects", ["项目经历"]="projects", ["项目经验"]="projects",
        ["skills"]="skills", ["technical skills"]="skills", ["technologies"]="skills", ["key skills"]="skills",
        ["technical expertise"]="skills", ["专业技能"]="skills", ["技能"]="skills",
        ["技术技能"]="skills", ["教育经历"]="education", ["工作经验"]="experience", ["项目"]="projects",
        ["personal profile"]="", ["professional summary"]="", ["个人简介"]="", ["联系方式"]="",
        ["certificates"]="", ["licenses"]="", ["证书"]="", ["资格证书"]="", ["认证"]="", ["contact details"]="",
        ["summary"]="", ["profile"]="", ["interests"]="", ["certifications"]="", ["references"]="",
        ["awards"]="", ["languages"]="", ["volunteering"]="", ["contact"]="", ["自我评价"]=""
    };

    public static string? Heading(string text) => Headings.GetValueOrDefault(text);

    public static ResumeReview Parse(string text)
    {
        Dictionary<string, List<string>> parts = new()
        {
            ["education"]=[], ["experience"]=[], ["projects"]=[], ["skills"]=[]
        };
        var section = "";
        foreach (var raw in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw;
            var colon = line.IndexOfAny([':', '：']);
            var heading = colon < 0 ? line : line[..colon].Trim();
            if (Headings.TryGetValue(heading, out var next))
            {
                section = next;
                line = colon < 0 ? "" : line[(colon+1)..].Trim();
            }
            if (section.Length > 0 && line.Length > 0) parts[section].Add(line);
        }
        return new(string.Join('\n', parts["education"]), string.Join('\n', parts["experience"]),
            string.Join('\n', parts["projects"]), string.Join('\n', parts["skills"]));
    }
}
