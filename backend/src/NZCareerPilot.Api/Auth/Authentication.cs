using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using NZCareerPilot.Application.Jobs;

namespace NZCareerPilot.Api.Auth;

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid? Id => Guid.TryParse(accessor.HttpContext?.User.FindFirst("sub")?.Value, out var id)
        && id != Guid.Empty ? id : null;
}

public static class Authentication
{
    public static void AddSupabase(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration.GetRequiredSection("Supabase");
        var issuer = config["Authority"] ?? throw new InvalidOperationException("Authority required.");
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser, CurrentUser>();
        builder.Services.AddHttpClient("SupabaseAuth", client =>
        {
            client.BaseAddress = new Uri(issuer + "/");
            client.DefaultRequestHeaders.Add("apikey", config["PublishableKey"]);
            client.Timeout = TimeSpan.FromSeconds(15);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        });
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = issuer;
                options.MapInboundClaims = false;
                options.IncludeErrorDetails = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = issuer,
                    ValidAudience = "authenticated",
                    ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = ctx =>
                    {
                        var principal = ctx.Principal!;
                        if (!Guid.TryParse(principal.FindFirst("sub")?.Value, out var id)
                            || id == Guid.Empty || !principal.HasClaim("role", "authenticated")
                            || principal.HasClaim(c => c.Type == "is_anonymous" && c.Value.Equals("true", StringComparison.OrdinalIgnoreCase)))
                            ctx.Fail("An authenticated user is required.");
                        return Task.CompletedTask;
                    }
                };
            });
        builder.Services.AddAuthorization();
    }
}
