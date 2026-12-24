using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Career;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Domain.Jobs;

namespace NZCareerPilot.Infrastructure.Career;

public sealed class Workflow(CareerDbContext db)
{
    public static Plan View(JobApplication a)
    {
        if (a.Plan != null) return JsonSerializer.Deserialize<Plan>(a.Plan)!;
        Step TaskFor(string name, int days) => new(name, days, a.UpdatedAt.AddDays(days));
        Step[] steps = a.Stage switch
        {
            ApplicationStage.Saved => [TaskFor("Check requirements and match your CV", 0), TaskFor("Review your cover letter", 1), TaskFor("Review and apply on the employer site", 2)],
            ApplicationStage.Applied => [TaskFor("Check for a reply", 5), TaskFor("Review a follow-up message", 7)],
            ApplicationStage.Interview => [TaskFor("Practise interview questions", 0), TaskFor("Confirm time and prepare questions", 1), TaskFor("Review a thank-you note", 2)],
            ApplicationStage.Offer => [TaskFor("Review offer terms and deadlines", 0), TaskFor("Decide how to respond", 2)],
            _ => []
        };
        return new(a.JobId, a.Stage.ToString(), a.UpdatedAt, 0, steps);
    }
    public async Task<Plan[]> List(CancellationToken ct) => (await db.Applications.AsNoTracking().ToListAsync(ct)).Select(View).Where(p => p.Steps.Length > 0).ToArray();
    public async Task<Plan> Update(Guid job, Change change, CancellationToken ct)
    {
        var row = await db.Applications.SingleOrDefaultAsync(a => a.JobId == job, ct) ?? throw new KnowledgeException(404, "Job unavailable.");
        var plan = View(row);
        if (change.Updated != plan.Updated || change.Revision != plan.Revision || change.Index < 0 || change.Index >= plan.Steps.Length)
            throw new KnowledgeException(409, "Your plan changed. Refresh before editing.");
        if (change.Due.Year is < 1900 or > 2200) throw new KnowledgeException(400, "Check your due date.");
        plan.Steps[change.Index] = plan.Steps[change.Index] with { Due = change.Due.ToUniversalTime(), Done = change.Done };
        plan = plan with { Revision = plan.Revision + 1 };
        row.Plan = JsonSerializer.Serialize(plan);
        await db.SaveChangesAsync(ct);
        return plan;
    }
}
