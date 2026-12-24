using Microsoft.EntityFrameworkCore;
using NZCareerPilot.Api.Auth;
using NZCareerPilot.Infrastructure;
using NZCareerPilot.Application.Jobs;
using NZCareerPilot.Infrastructure.Jobs;
using NZCareerPilot.Infrastructure.Resumes;
using NZCareerPilot.Application.Resumes;
using System.Threading.RateLimiting;
using NZCareerPilot.Application.Matching;
using NZCareerPilot.Infrastructure.Matching;

var builder = WebApplication.CreateBuilder(args);
builder.AddSupabase();
builder.Services.AddScoped<WorkspaceAccess>();
builder.Services.AddControllers(options => options.Filters.AddService<WorkspaceAccess>());
builder.Services.AddProblemDetails();
builder.Services.AddDbContext<CareerDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("CareerPilot"),
        pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", CareerDbContext.Schema)));
builder.Services.AddScoped<IJobRepository, JobRepository>();
builder.Services.AddScoped<IApplicationTracker, ApplicationTracker>();
builder.Services.AddScoped<JobService>();
builder.Services.AddSingleton(new NZCareerPilot.Application.Hiring.PortalAdmins(
    (builder.Configuration["Portal:AdminIds"]??"").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
        .Select(Guid.Parse).Where(id=>id!=Guid.Empty).ToHashSet()));
builder.Services.AddScoped<NZCareerPilot.Infrastructure.Hiring.HiringService>();
builder.Services.AddHttpClient("Boards",http=>{http.Timeout=TimeSpan.FromSeconds(12);http.MaxResponseContentBufferSize=16000000;})
    .ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
builder.Services.AddSingleton<NZCareerPilot.Application.Career.IBoards>(sp=>new NZCareerPilot.Infrastructure.Career.Boards(sp.GetRequiredService<IHttpClientFactory>().CreateClient("Boards")));
builder.Services.AddHostedService<BoardRefresh>();
builder.Services.AddScoped<NZCareerPilot.Infrastructure.Career.DiscoveryService>();
builder.Services.AddScoped<NZCareerPilot.Infrastructure.Career.Coach>();
builder.Services.AddScoped<NZCareerPilot.Infrastructure.Career.Workflow>();
builder.Services.AddScoped<IResumeLibrary, ResumeLibrary>();
builder.Services.AddHttpClient("CvExtraction", http =>
{
    http.Timeout = TimeSpan.FromSeconds(45);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddScoped<IResumeExtractor>(services =>
{
    var config = services.GetRequiredService<IConfiguration>();
    var client = services.GetRequiredService<IHttpClientFactory>().CreateClient("CvExtraction");
    return config["AI:Provider"]?.Trim().ToLowerInvariant() switch
    {
        "zhipu" => new ZhipuResumeExtractor(client, config["Zhipu:ApiKey"] ?? config["ZHIPU_API_KEY"],
            config["Zhipu:Model"] ?? "glm-4-flash"),
        "openai" => new OpenAiResumeExtractor(client, config["OpenAI:ApiKey"] ?? config["OPENAI_API_KEY"],
            config["OpenAI:Model"] ?? "gpt-5.4-mini"),
        _ => throw new InvalidOperationException("AI:Provider must be Zhipu or OpenAI.")
    };
});
builder.Services.AddScoped<NZCareerPilot.Infrastructure.Knowledge.KnowledgeAi>(sp =>
{
    var ai = sp.GetRequiredService<IResumeExtractor>();
    var config = sp.GetRequiredService<IConfiguration>();
    var zhipu = ai.Provider == "Zhipu";
    var key = config[ai.Provider + ":ApiKey"] ?? config[zhipu ? "ZHIPU_API_KEY" : "OPENAI_API_KEY"];
    var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient("CvExtraction");
    return new(http, key, new(ai.Provider, zhipu ? "embedding-3" : "text-embedding-3-small",
        zhipu ? 1024 : 1536, ai.Model, ai.Available));
});
builder.Services.AddScoped<NZCareerPilot.Application.Knowledge.IEmbeddingService>(sp =>
    sp.GetRequiredService<NZCareerPilot.Infrastructure.Knowledge.KnowledgeAi>());
builder.Services.AddScoped<NZCareerPilot.Application.Knowledge.IEvidenceSelector>(sp =>
    sp.GetRequiredService<NZCareerPilot.Infrastructure.Knowledge.KnowledgeAi>());
builder.Services.AddScoped<NZCareerPilot.Infrastructure.Knowledge.KnowledgeStore>();
builder.Services.AddScoped<NZCareerPilot.Application.Knowledge.IResumeKnowledgeSearch>(sp =>
    sp.GetRequiredService<NZCareerPilot.Infrastructure.Knowledge.KnowledgeStore>());
builder.Services.AddHostedService<KnowledgeWorker>();
builder.Services.AddSingleton(builder.Configuration.GetSection("JobMatching").Get<Weights>() ?? new Weights());
builder.Services.AddSingleton<Scoring>();
builder.Services.AddSingleton<ISkillGapService>(sp=>sp.GetRequiredService<Scoring>());
builder.Services.AddScoped<MatchAi>();
builder.Services.AddScoped<MatchService>();
builder.Services.AddScoped<IJobAnalysisService>(sp=>sp.GetRequiredService<MatchService>());
builder.Services.AddScoped<IResumeMatchingService>(sp=>sp.GetRequiredService<MatchService>());
builder.Services.AddScoped<IJobRecommendationService>(sp=>sp.GetRequiredService<MatchService>());
builder.Services.AddScoped<ICoverLetterService>(sp=>sp.GetRequiredService<MatchService>());
builder.Services.AddHostedService<MatchWorker>();
builder.Services.AddScoped<NZCareerPilot.Infrastructure.Agent.AgentMemory>();
builder.Services.AddScoped<NZCareerPilot.Infrastructure.Agent.AgentRuns>();
builder.Services.AddHostedService<AgentWorker>();
builder.Services.AddScoped<NZCareerPilot.Application.Agent.ICareerAgent, NZCareerPilot.Infrastructure.Agent.CareerAgent>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("cv-ai", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst("sub")?.Value ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/health/database", async (CareerDbContext db, CancellationToken ct) =>
{
    try
    {
        await db.Jobs.IgnoreQueryFilters().AnyAsync(ct);
        return Results.Ok(new { status = "ok" });
    }
    catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException or TimeoutException)
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
});
app.Run();

public partial class Program { }

