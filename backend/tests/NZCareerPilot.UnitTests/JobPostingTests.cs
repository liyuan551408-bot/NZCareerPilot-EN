using NZCareerPilot.Domain.Jobs;

namespace NZCareerPilot.UnitTests;

public class JobPostingTests
{
    [Theory]
    [InlineData(-1, 5)]
    [InlineData(0, -1)]
    [InlineData(6, 5)]
    public void RejectsInvalidRange(int min, int max) =>
        Assert.Throws<ArgumentException>(() => new JobPosting(Guid.NewGuid(), "Dev", "Test", "NZ", "C#", min, max));

    [Fact]
    public void AllowsUndisclosedSalaryAndTrimsText()
    {
        var job = new JobPosting(Guid.NewGuid(), " Dev ", " Test ", " NZ ", " C# ");
        Assert.Equal(("Dev", "Test", "NZ", "C#"), (job.Title, job.Company, job.Location, job.Description));
        Assert.Null(job.SalaryMin);
        Assert.Null(job.SalaryMax);
        Assert.Equal(TimeSpan.Zero, job.CreatedAt.Offset);
        Assert.Equal("Manual", job.SourceType);
    }

    [Fact]
    public void AllowsOneBoundOrEqualBounds()
    {
        _ = new JobPosting(Guid.NewGuid(), "Dev", "Test", "NZ", "C#", salaryMin: 10);
        _ = new JobPosting(Guid.NewGuid(), "Dev", "Test", "NZ", "C#", salaryMax: 10);
        _ = new JobPosting(Guid.NewGuid(), "Dev", "Test", "NZ", "C#", 10, 10);
    }
}

