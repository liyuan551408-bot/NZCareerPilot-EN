using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Application.Matching;

namespace NZCareerPilot.UnitTests;

public class ScoringTests
{
    private static readonly Scoring Engine = new(new Weights());
    private static Requirement Skill(int id, string name, bool required = true) => new(id, "Technical Skills", name, name, 0, required);
    private static Analysis Job(params Requirement[] requirements) => new("Dev", "Test", "NZ", "Unknown", requirements.ToList());

    [Theory]
    [InlineData("JavaScript", "Java", false)]
    [InlineData("C++", "C", false)]
    [InlineData("React Native", "React", false)]
    [InlineData("PostgreSQL", "SQL", false)]
    [InlineData(".NET Framework", ".NET", false)]
    [InlineData("I used TS", "TypeScript", true)]
    [InlineData("I used C Sharp", "C#", true)]
    [InlineData("Java", "C# or Java", true)]
    [InlineData("Postgres", "PostgreSQL", true)]
    public void SkillBoundaries(string text, string term, bool expected) => Assert.Equal(expected, Scoring.Mentions(text, term));

    [Fact]
    public void NormalisesAndReplaysTheSameWeightSnapshot()
    {
        var job = Job(Skill(1, "SQL"), Skill(2, "Docker", false), new(3, "Education", "BSc", "BSc", 0, true));
        List<Decision> rows = [new(1, "Matched", null, ""), new(2, "No Evidence", null, ""), new(3, "Partial", null, "")];
        var result = Engine.Evaluate(job, rows);
        Assert.Equal(80m, result.Dimensions[0].Score);
        Assert.Equal(74.5m, result.Score);
        Assert.Equal(result.Score, new Scoring(result.Rules).Evaluate(job, rows).Score);
        Assert.Equal("Low", Assert.Single(result.Gaps).Priority);
        Assert.Equal(70m, new Scoring(new() { TechnicalSkills = 30, Education = 30, WorkExperience = 20, ProjectExperience = 20 }).Evaluate(job, rows).Score);
        Assert.Throws<KnowledgeException>(() => new Scoring(new() { TechnicalSkills = 90 }).Evaluate(job, rows));
    }

    [Fact]
    public void HighScoreCannotHideUnverifiedMinimumExperience()
    {
        var job = Job(Skill(1, "SQL"), new(2, "Work Experience", "5 years", "Minimum 5 years", 8, true));
        var result = Engine.Evaluate(job, [new(1, "Matched", null, ""), new(2, "Partial", null, "")]);
        Assert.True(result.Score > 80);
        Assert.Equal("Verify requirements", result.Advice.Recommendation);
    }

    [Fact]
    public void JobTypeAloneIsInsufficient()
    {
        var result = Engine.Evaluate(Job(new Requirement(1, "Job Type", "Full-time", "Full-time", 0, true)), []);
        Assert.Null(result.Score);
        Assert.Equal("Insufficient evidence", result.Advice.Recommendation);
    }

    [Theory]
    [InlineData("No visa sponsorship", true, true, "Requirement not met")]
    [InlineData("Valid NZ work rights", false, false, "Requirement not met")]
    [InlineData("Valid NZ work rights", null, null, "Verify eligibility")]
    [InlineData("NZ citizen or permanent resident", true, false, "Verify eligibility")]
    [InlineData("Valid NZ work rights", true, false, "Strong match")]
    public void WorkConditionsRemainIndependent(string text, bool? rights, bool? sponsorship, string expected)
    {
        Requirement condition = new(2, "Work Eligibility", text, text, 0, true);
        var result = Engine.Evaluate(Job(Skill(1, "C#"), condition), [new(1, "Matched", null, ""), Scoring.Eligibility(condition, new(rights, sponsorship, false))]);
        Assert.Equal(100m, result.Score);
        Assert.Equal(expected, result.Advice.Recommendation);
    }
}
