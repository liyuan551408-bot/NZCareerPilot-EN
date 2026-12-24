using System.ComponentModel.DataAnnotations;
namespace NZCareerPilot.Application.Career;

public record Preferences([MaxLength(80)] string Role = "", [MaxLength(80)] string City = "", [MaxLength(180)] string Skills = "",
    [MaxLength(30)] string Mode = "", [MaxLength(30)] string Type = "", [Range(0, 9999999)] int? Minimum = null,
    [Range(0, 9999999)] int? Maximum = null, bool Sponsorship = false, [Range(0, 365)] int Days = 0, bool ConfirmedOnly = false);
public record Listing(string Key, string Title, string Company, string Location, string Mode, string Type, string Description,
    DateTimeOffset Published, string Url, string Visa, string? Salary, int? Min, int? Max);
public record RankedJob(Listing Job, string[] Signals, Guid? SavedId, double? Similarity = null);
public record Board(Listing[] Jobs, DateTimeOffset Updated, string[] Failed);
public interface IBoards { Task<Board> Read(CancellationToken ct); }
public record Discovery(Preferences Preferences, RankedJob[] Results, DateTimeOffset Updated, string[] Failed, string Provider, string Model, bool Available);
public record Share(bool Consent, string Provider, string Model);
public record Semantic(Share Approval, [Required, MaxLength(300)] string Query, [Required, MinLength(1), MaxLength(8)] string[] Keys);
public record Round(string Topic, string Question, string? Answer = null, string? Strength = null, string? Improve = null, string? FollowUp = null, string? Model = null);
public record Practice(Guid Id, Guid JobId, DateTimeOffset Started, int Revision, Round[] Rounds);
public record PracticeAnswer(int Revision, [Required, MaxLength(2500)] string Text, Share? Approval);
public record Step(string Name, int Delay, DateTimeOffset Due, bool Done = false);
public record Plan(Guid JobId, string Stage, DateTimeOffset Updated, int Revision, Step[] Steps);
public record Change(DateTimeOffset Updated, int Revision, int Index, bool Done, DateTimeOffset Due);

