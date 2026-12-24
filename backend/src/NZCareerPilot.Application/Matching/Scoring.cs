using System.Text.RegularExpressions;
using NZCareerPilot.Application.Knowledge;

namespace NZCareerPilot.Application.Matching;

public sealed class Scoring(Weights rules) : ISkillGapService
{
    private static readonly string[][] Aliases = [
        ["C#","C Sharp"],["JavaScript","JS"],["TypeScript","TS"],["Postgres","PostgreSQL"],
        ["React","React.js"],["AWS","Amazon Web Services"],[".NET","dotnet"],["Node.js","NodeJS"]
    ];
    public static string Canonical(string term) =>
        Aliases.FirstOrDefault(a => a.Contains(term, StringComparer.OrdinalIgnoreCase))?[0] ?? term;

    public static bool Mentions(string text, string term)
    {
        foreach (var choice in Regex.Split(term, @"\s+or\s+|或者|或", RegexOptions.IgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(choice)) continue;
            foreach (var alias in Aliases.FirstOrDefault(a => a.Contains(choice, StringComparer.OrdinalIgnoreCase)) ?? [choice])
            {
                var suffix = alias.Equals("React", StringComparison.OrdinalIgnoreCase) ? @"(?!\s+Native)" :
                    alias.Equals(".NET", StringComparison.OrdinalIgnoreCase) ? @"(?!\s+Framework)" : "";
                if (Regex.IsMatch(text, @"(?<![a-z0-9])" + Regex.Escape(alias) + @"(?![a-z0-9+#])" + suffix,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))) return true;
            }
        }
        return false;
    }

    public static Decision Eligibility(Requirement r, Rights rights)
    {
        // Check both English and Chinese wording when assessing work eligibility.
        var noSponsor = Regex.IsMatch(r.Quote, @"no (?:visa )?sponsor|(?:cannot|can't|unable to|do not|won't|without) (?:provide )?(?:visa )?sponsor|sponsorship (?:is )?not (?:available|provided)|不提供.{0,5}担保", RegexOptions.IgnoreCase);
        var work = Regex.IsMatch(r.Quote, @"right[s]? to work|work rights|eligible to work|工作权", RegexOptions.IgnoreCase);
        var special = Regex.IsMatch(r.Quote, @"citizen|permanent residen|unrestricted|公民|永居", RegexOptions.IgnoreCase);
        var conflict = (noSponsor && rights.Sponsorship == true) || (work && rights.RightsToWork == false);
        var clear = (work || noSponsor) && !special && (!work || rights.RightsToWork == true && rights.LimitedHours == false)
            && (!noSponsor || rights.Sponsorship == false);
        return new(r.Id, conflict ? "Not Met" : clear ? "Matched" : "Unknown", null,
            conflict ? "Your stated work conditions conflict with this requirement." :
            clear ? "Consistent with your self-reported information." : "Check the employer’s terms and your work conditions.");
    }

    public Result Evaluate(Analysis job, List<Decision> rows)
    {
        var groups = new Dictionary<string, int>
        {
            ["Technical Skills"] = rules.TechnicalSkills,
            ["Work Experience"] = rules.WorkExperience,
            ["Project Experience"] = rules.ProjectExperience,
            ["Education"] = rules.Education
        };
        if (groups.Values.Any(v => v < 0 || v > 100) || groups.Values.Sum() != 100 || rules.RequiredSkillWeight is <= 0 or >= 1
           || rules.Partial is < 0 or > 1 || rules.Transferable < 0 || rules.Transferable > rules.Partial)
            throw new KnowledgeException(503, "Invalid matching weights.");
        var map = rows.ToDictionary(r => r.Requirement);
        decimal Factor(Requirement r) => map[r.Id].Status switch
        {
            "Matched" => 1,
            "Partial" => rules.Partial,
            "Transferable" => rules.Transferable,
            _ => 0
        };
        List<Dimension> dims = [];
        foreach (var (kind, weight) in groups)
        {
            var applicable = job.Requirements.Where(r => r.Kind == kind).ToArray();
            var mandatory = applicable.Where(r => r.Required).ToArray();
            var other = applicable.Where(r => !r.Required).ToArray();
            decimal? value = applicable.Length == 0 ? null :
                mandatory.Length == 0 || other.Length == 0 ? applicable.Average(Factor) :
                mandatory.Average(Factor) * rules.RequiredSkillWeight + other.Average(Factor) * (1 - rules.RequiredSkillWeight);
            dims.Add(new(kind, weight, value == null ? null : Math.Round(value.Value * 100, 2)));
        }
        var total = dims.Where(d => d.Score != null).Sum(d => d.Weight);
        decimal? score = total == 0 ? null : Math.Round(dims.Sum(d => (d.Score ?? 0) * d.Weight) / total, 1);
        var conditions = job.Requirements.Where(r => r.Kind == "Work Eligibility").Select(r => map[r.Id].Status).ToList();
        string eligibility = conditions.Count == 0 ? "Not specified" : conditions.Contains("Not Met") ? "Requirement not met" :
            conditions.All(s => s == "Matched") ? "Eligible (self-reported)" : "Needs verification";
        var blockers = eligibility == "Requirement not met" || job.Requirements.Any(r => r.Kind != "Job Type" && r.Required && map[r.Id].Status == "Not Met");
        var uncheckedRequired = job.Requirements.Any(r => r.Kind != "Job Type" && r.Required && map[r.Id].Status != "Matched");
        var verifyMinimum = job.Requirements.Any(r => r.Required && groups.ContainsKey(r.Kind)
            && map[r.Id].Status != "Matched" && Regex.IsMatch(r.Term,
                @"\d+\+?\s*(years?|yrs?|年)|licen[cs]e|registration|clearance|certification|执照|资质", RegexOptions.IgnoreCase));
        string verdict = blockers ? "Requirement not met" : eligibility == "Needs verification" ? "Verify eligibility" :
            verifyMinimum ? "Verify requirements" :
            score is null ? "Insufficient evidence" : score >= 85 && !uncheckedRequired ? "Strong match" :
            score >= 70 ? "Worth applying" : score >= 50 ? "Stretch opportunity" : "Improve first";
        var projects = rows.Where(d => d.Evidence?.Chunk.Section == "Projects" && d.Status is "Matched" or "Partial")
            .Select(d => d.Evidence!.Chunk.Sequence).Distinct().Take(3).ToArray();
        var changes = rows.Where(d => d.Evidence != null && d.Status != "Not Met").Select(d =>
        {
            var term = job.Requirements.Single(r => r.Id == d.Requirement).Term;
            var section = $"{d.Evidence!.Chunk.Section} [{d.Evidence.Chunk.Sequence}]";
            if (d.Status != "Matched") return $"Clarify how {section} relates to {term}. Distinguish related skills from direct experience.";
            return d.Focus switch
            {
                "Collaboration" => $"In {section}, clarify your own contribution to the team’s work on {term}.",
                "Debugging" => $"Add one verified problem, diagnosis and fix involving {term} to {section}.",
                "Tradeoff" => $"Use {section} to explain a design choice involving {term} and the outcome.",
                _ => $"Highlight the evidence for {term} in {section}. Include only outcomes you can verify."
            };
        })
            .Distinct().Take(4).ToArray();
        var questions = job.Requirements.Where(r => groups.ContainsKey(r.Kind)).OrderByDescending(r => r.Required)
            .Take(6).Select(r =>
            {
                var d = map[r.Id];
                if (d.Evidence == null) return $"How would you meet the requirement “{r.Term}”, and what would you need to learn?";
                var source = $"{d.Evidence.Chunk.Section} [{d.Evidence.Chunk.Sequence}]";
                return d.Focus switch
                {
                    "Tradeoff" => $"Using {source}, what alternatives would you consider for {r.Term}, and why?",
                    "Collaboration" => $"How would you explain a decision about {r.Term} to a teammate? Refer to {source}.",
                    "Debugging" => $"How would you diagnose a problem involving {r.Term} in the context of {source}?",
                    "Learning" => $"How could you build on {source} to strengthen your knowledge of {r.Term}?",
                    _ => $"In {source}, what did you personally contribute that relates to {r.Term}?"
                };
            }).ToArray();
        return new(job, dims, score, eligibility, rows, AnalyzeSkillGap(job, rows), new(verdict, changes, questions, projects), rules);
    }

    public List<Gap> AnalyzeSkillGap(Analysis job, List<Decision> decisions)
    {
        var project = decisions.Select(d => d.Evidence?.Chunk).FirstOrDefault(c => c?.Section == "Projects");
        return job.Requirements.Where(r => r.Kind == "Technical Skills").OrderByDescending(r => r.Required).Select(r =>
        {
            var d = decisions.Single(d => d.Requirement == r.Id);
            var level = r.Required ? "High" : d.Status is "Partial" or "Transferable" ? "Medium" : "Low";
            return new Gap(r.Id, level, d.Status == "No Evidence" ? "Check for existing evidence before starting training." :
                d.Status == "Not Met" ? "Build this skill." : "Strengthen your evidence.", [
                $"Review the fundamentals of {r.Term} against the job requirement.",
                project==null?$"Create a small practice project using {r.Term}.":$"Try {r.Term} in a practice extension of project [{project.Sequence}].",
                "Test the result, document a trade-off and add verified outcomes to your CV."]);
        }).Where(g => decisions.Single(d => d.Requirement == g.Requirement).Status != "Matched").ToList();
    }
}
