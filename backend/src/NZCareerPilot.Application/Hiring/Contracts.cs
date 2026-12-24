using System.ComponentModel.DataAnnotations;
using NZCareerPilot.Domain.Hiring;
namespace NZCareerPilot.Application.Hiring;

public sealed record PortalAdmins(HashSet<Guid> Ids);
public record Enrol([Required, MaxLength(120)] string Name, [Required, MaxLength(300)] string Website, [Required, EmailAddress, MaxLength(180)] string Contact, int Revision = 0);
public record Vacancy([Required, MaxLength(140)] string Title, [Required, MaxLength(120)] string Location,
    [Required, MinLength(20), MaxLength(18000)] string Description, [Required] string Mode, [Required] string Type);
public record Decision(string Status, int Revision, [MaxLength(400)] string Reason = "");
public record Apply([Required, MaxLength(100)] string Name, [Required, EmailAddress, MaxLength(180)] string Email,
    [Required, MaxLength(2500)] string Message, [MaxLength(30000)] string Resume, bool Consent, int Revision);
public record CompanyView(Guid Id, string Name, string Website, string Contact, string Status, string Reason, int Revision);
public record VacancyView(Guid Id, string Company, Guid CompanyId, string Title, string Location, string Description, string Mode, string Type,
    string Status, string Reason, int Revision, DateTimeOffset Updated);
public record Candidate(Guid Id, Guid OpeningId, string Name, string Email, string Message, string Resume, string Status, int Revision, DateTimeOffset Updated);
public record ApplicationStatus(Guid Id, Guid OpeningId, string Title, string Company, string Status, int Revision, DateTimeOffset Updated);
public record EmployerView(CompanyView? Company, List<VacancyView> Openings, List<Candidate> Candidates);
public record AdminView(List<CompanyView> Companies, List<VacancyView> Openings, List<Moderation> Events);

