using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Resumes;
using NZCareerPilot.Domain.Resumes;

namespace NZCareerPilot.Infrastructure.Resumes;

public sealed class ResumeLibrary(CareerDbContext db, ICurrentUser user) : IResumeLibrary
{
    public Task<List<ResumeSummary>> List(CancellationToken ct) =>
        db.Resumes.OrderByDescending(r => r.UpdatedAt)
            .Select(r => new ResumeSummary(r.Id, r.Name, r.LatestVersion, r.UpdatedAt)).ToListAsync(ct);

    public async Task<List<VersionSummary>?> History(Guid id, CancellationToken ct)
    {
        var versions = await db.ResumeVersions.Where(v => v.ResumeId == id).OrderByDescending(v => v.Number)
            .Select(v => new VersionSummary(v.Id, v.Number, v.FileName, v.CreatedAt, v.ReviewedAt)).ToListAsync(ct);
        return versions.Count == 0 ? null : versions;
    }

    public Task<ResumeVersion?> Get(Guid id, CancellationToken ct) =>
        db.ResumeVersions.SingleOrDefaultAsync(v => v.Id == id, ct);

    public async Task<ResumeVersion?> Upload(Guid? id, string fileName, Stream content, CancellationToken ct)
    {
        Resume? resume;
        if (id is null)
        {
            resume = new Resume
            {
                Name = Path.GetFileNameWithoutExtension(fileName),
                OwnerId = user.Id ?? throw new UnauthorizedAccessException()
            };
            db.Resumes.Add(resume);
        }
        else
        {
            resume = await db.Resumes.SingleOrDefaultAsync(r => r.Id == id, ct);
            if (resume is null) return null;
        }

        var text = DocumentReader.Extract(content, fileName, ct);
        var version = new ResumeVersion
        {
            ResumeId = resume.Id, FileName = fileName, OriginalText = text, Number = ++resume.LatestVersion
        };
        Apply(version, ResumeParser.Parse(text));
        resume.UpdatedAt = version.CreatedAt;
        db.ResumeVersions.Add(version);
        await db.SaveChangesAsync(ct);
        return version;
    }

    public async Task<ResumeVersion?> Review(Guid id, ResumeReview review, CancellationToken ct)
    {
        var version = await Get(id, ct);
        if (version is null) return null;
        Apply(version, review);
        version.ReviewedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return version;
    }

    private static void Apply(ResumeVersion version, ResumeReview review)
    {
        version.Education = review.Education?.Trim() ?? "";
        version.Experience = review.Experience?.Trim() ?? "";
        version.Projects = review.Projects?.Trim() ?? "";
        version.Skills = review.Skills?.Trim() ?? "";
    }

    public async Task<bool> Delete(Guid id, CancellationToken ct)
    {
        var resume = await db.Resumes.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (resume is null) return false;
        db.Resumes.Remove(resume);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
