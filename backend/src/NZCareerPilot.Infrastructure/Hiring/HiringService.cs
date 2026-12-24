using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Application.Career;
using NZCareerPilot.Application.Hiring;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Application.Knowledge;
using NZCareerPilot.Domain.Hiring;
using NZCareerPilot.Domain.Jobs;

namespace NZCareerPilot.Infrastructure.Hiring;

public sealed class HiringService(CareerDbContext db, ICurrentUser user, PortalAdmins admins)
{
    private Guid Actor => user.Id ?? throw new KnowledgeException(401, "Sign in first.");
    private static KnowledgeException Forbidden() => new(403, "You do not have access to this workspace.");
    private static KnowledgeException Missing() => new(404, "This record is unavailable.");
    private static KnowledgeException Conflict() => new(409, "The status has changed. Refresh this workspace.");
    private static KnowledgeException Invalid(string message) => new(400, message);
    private void Admin() { if (!admins.Ids.Contains(Actor)) throw Forbidden(); }
    private async Task<Company> Approved(CancellationToken ct) =>
        await db.Companies.SingleOrDefaultAsync(c => c.OwnerId == Actor && c.Status == "Approved", ct) ?? throw Forbidden();
    private static CompanyView View(Company c) => new(c.Id, c.Name, c.Website, c.Contact, c.Status, c.Reason, c.Revision);
    private static Candidate View(Submission s) => new(s.Id, s.OpeningId, s.Name, s.Email, s.Message, s.Resume, s.Status, s.Revision, s.Updated);
    private static IQueryable<VacancyView> Openings(CareerDbContext db, bool published, Guid? job = null, Guid? company = null) =>
        from j in db.Openings.AsNoTracking()
        join c in db.Companies on j.CompanyId equals c.Id
        where (!published || j.Status == "Published" && c.Status == "Approved") && (job == null || j.Id == job) && (company == null || c.Id == company)
        orderby j.Updated descending
        select new VacancyView(j.Id, c.Name, c.Id, j.Title, j.Location, j.Description, j.Mode, j.Type, j.Status, published ? "" : j.Reason, j.Revision, j.Updated);
    public static async Task<Listing[]> Published(CareerDbContext db, CancellationToken ct, Guid? id = null)
    {
        var rows = await Openings(db, true, id).ToListAsync(ct);
        return rows.Select(j => new Listing(j.Id.ToString(), j.Title, j.Company, j.Location, j.Mode, j.Type, j.Description,
            j.Updated, "/opportunities/" + j.Id, "Unknown", null, null, null)).ToArray();
    }
    public async Task<VacancyView> Posting(Guid id, CancellationToken ct) =>
        await Openings(db, true, id).SingleOrDefaultAsync(ct) ?? throw Missing();
    public async Task<EmployerView> Employer(CancellationToken ct)
    {
        var c = await db.Companies.AsNoTracking().SingleOrDefaultAsync(x => x.OwnerId == Actor, ct);
        if (c == null || c.Status != "Approved") return new(c == null ? null : View(c), [], []);
        var jobs = await Openings(db, false, company: c.Id).ToListAsync(ct);
        var candidates = await (from s in db.Submissions.AsNoTracking()
                                join j in db.Openings on s.OpeningId equals j.Id
                                where j.CompanyId == c.Id && s.Status != "Withdrawn"
                                orderby s.Updated descending
                                select s).ToListAsync(ct);
        return new(View(c), jobs, candidates.Select(View).ToList());
    }
    public async Task<CompanyView> Register(Enrol body, CancellationToken ct)
    {
        if (!Uri.TryCreate(body.Website.Trim(), UriKind.Absolute, out var site) || site.Scheme != "https" || site.UserInfo != "" || site.HostNameType != UriHostNameType.Dns)
            throw Invalid("Enter an HTTPS company website.");
        var c = await db.Companies.SingleOrDefaultAsync(x => x.OwnerId == Actor, ct);
        if (c == null) { c = new Company { OwnerId = Actor }; db.Companies.Add(c); }
        else if (c.Revision != body.Revision || c.Status != "Declined") throw Conflict();
        c.Name = body.Name.Trim(); c.Website = site.AbsoluteUri; c.Contact = body.Contact.Trim();
        c.Status = "Pending"; c.Reason = ""; c.Revision++;
        await db.SaveChangesAsync(ct);
        return View(c);
    }
    public async Task<Guid> Submit(Vacancy input, CancellationToken ct)
    {
        var c = await Approved(ct);
        if (input.Mode is not ("Remote" or "OnSite" or "Hybrid") || input.Type is not ("FullTime" or "PartTime" or "Intern" or "Contract" or "Temporary")
            || input.Description.Trim().Length < 20) throw Invalid("Provide job details and a supported workplace and job type.");
        var row = new Opening { CompanyId = c.Id, Title = input.Title.Trim(), Location = input.Location.Trim(), Description = input.Description.Trim(), Type = input.Type, Mode = input.Mode };
        db.Openings.Add(row);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }
    public async Task<bool> Close(Guid id, int revision, CancellationToken ct)
    {
        var c = await Approved(ct);
        var j = await db.Openings.SingleOrDefaultAsync(x => x.Id == id && x.CompanyId == c.Id, ct) ?? throw Missing();
        if (j.Revision != revision || j.Status is not ("Pending" or "Published")) throw Conflict();
        j.Status = "Closed"; j.Updated = DateTimeOffset.UtcNow; j.Revision++;
        await db.SaveChangesAsync(ct);
        return true;
    }
    public async Task<AdminView> Moderation(CancellationToken ct)
    {
        Admin();
        var companies = await db.Companies.AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct);
        return new(companies.Select(View).ToList(), await Openings(db, false).ToListAsync(ct),
            await db.ModerationLog.AsNoTracking().OrderByDescending(e => e.Created).Take(100).ToListAsync(ct));
    }
    public async Task<bool> Review(string kind, Guid id, Decision decision, CancellationToken ct)
    {
        Admin();
        string name;
        var reason = decision.Reason.Trim();
        if (decision.Status is "Suspended" or "Declined" or "Closed" && reason == "") throw Invalid("Provide a reason for this decision.");
        if (kind == "company")
        {
            var c = await db.Companies.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing();
            if (c.OwnerId == Actor) throw Forbidden();
            if (c.Revision != decision.Revision || (c.Status, decision.Status) is not (("Pending", "Approved" or "Declined") or ("Approved", "Suspended") or ("Suspended", "Approved"))) throw Conflict();
            name = c.Name;
            c.Status = decision.Status; c.Reason = reason; c.Revision++;
        }
        else if (kind == "opening")
        {
            var j = await db.Openings.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing();
            var c = await db.Companies.SingleAsync(x => x.Id == j.CompanyId, ct);
            if (c.OwnerId == Actor) throw Forbidden();
            if (j.Revision != decision.Revision || decision.Status == "Published" && c.Status != "Approved"
                || (j.Status, decision.Status) is not (("Pending", "Published" or "Declined") or ("Published", "Closed"))) throw Conflict();
            name = j.Title;
            j.Status = decision.Status; j.Reason = reason; j.Revision++; j.Updated = DateTimeOffset.UtcNow;
        }
        else throw Missing();
        db.ModerationLog.Add(new() { Actor = Actor, Subject = id, Kind = kind, Name = name, Action = decision.Status, Reason = reason });
        await db.SaveChangesAsync(ct);
        return true;
    }
    public async Task<List<ApplicationStatus>> Mine(CancellationToken ct) => await (
        from s in db.Submissions.AsNoTracking()
        join j in db.Openings on s.OpeningId equals j.Id
        join c in db.Companies on j.CompanyId equals c.Id
        where s.ApplicantId == Actor
        orderby s.Updated descending
        select new ApplicationStatus(s.Id, j.Id, j.Title, c.Name, s.Status, s.Revision, s.Updated)).ToListAsync(ct);
    public async Task<Guid> Send(Guid id, Apply input, CancellationToken ct)
    {
        if (!input.Consent) throw Invalid("Review the data and confirm sharing with the employer.");
        var j = await Posting(id, ct);
        if (j.Revision != input.Revision || await db.Submissions.AnyAsync(s => s.OpeningId == id && s.ApplicantId == Actor, ct)) throw Conflict();
        if (await db.Companies.AnyAsync(c => c.Id == j.CompanyId && c.OwnerId == Actor, ct)) throw Forbidden();
        var row = new Submission { ApplicantId = Actor, OpeningId = id, Name = input.Name.Trim(), Email = input.Email.Trim(), Message = input.Message.Trim(), Resume = input.Resume.Trim() };
        db.Submissions.Add(row);
        await db.SaveChangesAsync(ct);
        return row.Id;
    }
    public async Task<bool> Withdraw(Guid id, int revision, CancellationToken ct)
    {
        var s = await db.Submissions.SingleOrDefaultAsync(x => x.Id == id && x.ApplicantId == Actor, ct) ?? throw Missing();
        if (s.Status == "Withdrawn" || s.Revision != revision) throw Conflict();
        s.Status = "Withdrawn"; s.Name = s.Email = s.Message = s.Resume = "";
        s.Revision++; s.Updated = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }
    public async Task<bool> Advance(Guid id, Decision input, CancellationToken ct)
    {
        var c = await Approved(ct);
        var s = await db.Submissions.SingleOrDefaultAsync(x => x.Id == id && db.Openings.Any(j => j.Id == x.OpeningId && j.CompanyId == c.Id), ct) ?? throw Missing();
        if (s.Revision != input.Revision || (s.Status, input.Status) is not (("Applied", "Interview" or "Rejected") or ("Interview", "Offer" or "Rejected"))) throw Conflict();
        s.Status = input.Status; s.Revision++; s.Updated = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
