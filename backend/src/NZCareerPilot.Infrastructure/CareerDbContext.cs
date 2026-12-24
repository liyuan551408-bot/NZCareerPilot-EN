using NZCareerPilot.Domain.Hiring;
using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Domain.Jobs;
using NZCareerPilot.Domain.Resumes;
using NZCareerPilot.Application.Jobs;

namespace NZCareerPilot.Infrastructure;

public sealed class CareerDbContext(DbContextOptions<CareerDbContext> options, ICurrentUser user) : DbContext(options)
{
    private Guid? CurrentOwner => user.Id;
    public const string Schema = "careerpilot";
    internal DbSet<Company> Companies => Set<Company>();
    internal DbSet<Opening> Openings => Set<Opening>();
    internal DbSet<Submission> Submissions => Set<Submission>();
    internal DbSet<Moderation> ModerationLog => Set<Moderation>();
    public DbSet<SearchProfile> SearchProfiles => Set<SearchProfile>();
    public DbSet<PracticeSession> Practices => Set<PracticeSession>();
    public DbSet<JobPosting> Jobs => Set<JobPosting>();
    public DbSet<JobApplication> Applications => Set<JobApplication>();
    public DbSet<ApplicationActivity> Activities => Set<ApplicationActivity>();
    public DbSet<Resume> Resumes => Set<Resume>();
    public DbSet<ResumeVersion> ResumeVersions => Set<ResumeVersion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        var company = modelBuilder.Entity<Company>();
        company.ToTable("companies");
        company.HasIndex(x => x.OwnerId).IsUnique();
        company.Property(x => x.Revision).IsConcurrencyToken();
        var opening = modelBuilder.Entity<Opening>();
        opening.ToTable("openings");
        opening.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId);
        opening.Property(x => x.Revision).IsConcurrencyToken();
        opening.HasIndex(x => new { x.Status, x.Updated });
        var entry = modelBuilder.Entity<Submission>();
        entry.ToTable("submissions");
        entry.HasOne<Opening>().WithMany().HasForeignKey(x => x.OpeningId);
        entry.HasIndex(x => new { x.ApplicantId, x.OpeningId }).IsUnique();
        entry.Property(x => x.Revision).IsConcurrencyToken();
        var audit = modelBuilder.Entity<Moderation>();
        audit.ToTable("moderation_log");
        audit.HasIndex(x => x.Created);
        foreach (var entity in new[] { company.Metadata, opening.Metadata, entry.Metadata, audit.Metadata })
            foreach (var field in entity.GetProperties())
                field.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(field.Name));
        var resume = modelBuilder.Entity<Resume>();
        resume.ToTable("resumes");
        resume.Property(r => r.Id).ValueGeneratedNever();
        resume.Property(r => r.OwnerId).IsConcurrencyToken();
        resume.Property(r => r.LatestVersion).IsConcurrencyToken();
        resume.HasIndex(r => new { r.OwnerId, r.UpdatedAt });
        resume.HasQueryFilter(r => r.OwnerId == CurrentOwner);
        var version = modelBuilder.Entity<ResumeVersion>();
        version.ToTable("resume_versions");
        version.Property(v => v.Id).ValueGeneratedNever();
        version.Property(v => v.ReviewedAt).IsConcurrencyToken();
        version.HasOne<Resume>().WithMany(r => r.Versions).HasForeignKey(v => v.ResumeId);
        version.HasIndex(v => new { v.ResumeId, v.Number }).IsUnique();
        version.HasQueryFilter(v => Resumes.Any(r => r.Id == v.ResumeId && r.OwnerId == CurrentOwner));
        foreach (var entity in new[] { resume.Metadata, version.Metadata })
            foreach (var field in entity.GetProperties())
                field.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(field.Name));
        var job = modelBuilder.Entity<JobPosting>();
        job.ToTable("jobs", table =>
        {
            table.HasCheckConstraint("valid_salary",
                "salary_min >= 0 AND salary_max >= 0 AND salary_min <= salary_max");
            table.HasCheckConstraint("required_text",
                "btrim(title) <> '' AND btrim(company) <> '' AND btrim(location) <> '' AND btrim(description) <> ''");
        });
        job.HasKey(j => j.Id);
        job.Property(j => j.OwnerId).HasColumnName("owner_id").IsConcurrencyToken();
        job.HasQueryFilter(j => j.OwnerId == CurrentOwner);
        job.Property(j => j.Id).HasColumnName("id").ValueGeneratedNever();
        job.Property(j => j.CreatedAt).HasColumnName("created_at");
        job.Property(j => j.Title).HasColumnName("title").IsRequired();
        job.Property(j => j.Company).HasColumnName("company").IsRequired();
        job.Property(j => j.Location).HasColumnName("location").IsRequired();
        job.Property(j => j.Description).HasColumnName("description").IsRequired();
        job.Property(j => j.SalaryMin).HasColumnName("salary_min");
        job.Property(j => j.SalaryMax).HasColumnName("salary_max");
        job.HasIndex(j => new { j.OwnerId, j.CreatedAt });

        var application = modelBuilder.Entity<JobApplication>();
        application.ToTable("applications");
        application.HasKey(a => a.JobId);
        application.Property(a => a.JobId).HasColumnName("job_id").ValueGeneratedNever();
        application.Property(a => a.Stage).HasColumnName("status").HasConversion<string>();
        application.Property(a => a.UpdatedAt).HasColumnName("updated_at").IsConcurrencyToken();
        application.HasOne<JobPosting>().WithOne().HasForeignKey<JobApplication>(a => a.JobId);
        application.HasQueryFilter(a => Jobs.Any(j => j.Id == a.JobId && j.OwnerId == CurrentOwner));

        job.Property(j => j.SourceUrl).HasColumnName("source_url");
        job.HasIndex(j => new { j.OwnerId, j.SourceUrl }).IsUnique().HasFilter("source_url is not null");
        application.Property(a => a.Plan).HasColumnName("plan").IsConcurrencyToken();
        var pref = modelBuilder.Entity<SearchProfile>();
        pref.ToTable("search_profiles");
        pref.HasKey(p => p.OwnerId);
        pref.Property(p => p.OwnerId).HasColumnName("owner_id").ValueGeneratedNever();
        pref.Property(p => p.Settings).HasColumnName("settings");
        pref.HasQueryFilter(p => p.OwnerId == CurrentOwner);
        var practice = modelBuilder.Entity<PracticeSession>();
        practice.ToTable("practice_sessions");
        practice.Property(p => p.Id).ValueGeneratedNever();
        practice.Property(p => p.Revision).IsConcurrencyToken();
        practice.HasOne<JobPosting>().WithMany().HasForeignKey(p => p.JobId);
        practice.HasQueryFilter(p => Jobs.Any(j => j.Id == p.JobId && j.OwnerId == CurrentOwner));
        foreach (var field in practice.Metadata.GetProperties())
            field.SetColumnName(System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(field.Name));
        var activity = modelBuilder.Entity<ApplicationActivity>();
        activity.ToTable("activities");
        activity.HasKey(a => a.Id);
        activity.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        activity.Property(a => a.JobId).HasColumnName("job_id");
        activity.Property(a => a.Stage).HasColumnName("status").HasConversion<string>();
        activity.Property(a => a.OccurredAt).HasColumnName("occurred_at");
        activity.HasOne<JobApplication>().WithMany().HasForeignKey(a => a.JobId);
        activity.HasIndex(a => new { a.JobId, a.OccurredAt });
        activity.HasQueryFilter(a => Jobs.Any(j => j.Id == a.JobId && j.OwnerId == CurrentOwner));
    }
}
