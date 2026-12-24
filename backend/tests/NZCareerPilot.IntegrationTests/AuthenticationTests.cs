using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using NZCareerPilot.Application.Jobs;

namespace NZCareerPilot.IntegrationTests;

public partial class JobsApiTests
{
    private const string Issuer = "https://auth.example.test";
    private static readonly ECDsaSecurityKey Key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256))
        { KeyId = "integration" };

    private static void ConfigureAuth(IServiceCollection services)
    {
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            options.TokenValidationParameters.ValidIssuer = Issuer;
            var config = new OpenIdConnectConfiguration { Issuer = Issuer };
            config.SigningKeys.Add(Key);
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(config);
        });
        services.AddHttpClient("SupabaseAuth").ConfigurePrimaryHttpMessageHandler(() => new TestAuth());
    }

    private static HttpClient Login(WebApplicationFactory<Program> app, string audience = "authenticated",
        string issuer = Issuer, string role = "authenticated", int minutes = 5, string? sub = null)
    {
        var client = app.CreateClient();
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = new Dictionary<string, object> { ["sub"] = sub ?? Guid.NewGuid().ToString(), ["role"] = role },
            NotBefore = DateTime.UtcNow.AddMinutes(-10),
            Expires = DateTime.UtcNow.AddMinutes(minutes),
            SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.EcdsaSha256)
        });
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    [Fact]
    public async Task RejectsUntrustedIdentities()
    {
        using var app = CreateApp();
        foreach (var client in new[] { app.CreateClient(), Login(app, audience: "other"),
            Login(app, issuer: "https://other.test"), Login(app, minutes: -5),
            Login(app, role: "anon"), Login(app, sub: "invalid") })
        {
            using (client)
            {
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Route)).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
            }
        }
    }

    [Fact]
    public async Task OtherUsersCannotSeeOrChangeJobs()
    {
        using var app = CreateApp();
        var bobId = Guid.NewGuid();
        using var alice = Login(app);
        using var bob = Login(app, sub: bobId.ToString());
        var response = await alice.PostAsJsonAsync(Route, new
            { Sample.Title, Sample.Company, Sample.Location, Sample.Description, ownerId = bobId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var uri = response.Headers.Location!;
        Assert.Empty((await bob.GetFromJsonAsync<JobResponse[]>(Route))!);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync(uri)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PutAsJsonAsync(uri, Sample with { Title = "Other" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync(uri)).StatusCode);
        Assert.Equal(Sample.Title, (await alice.GetFromJsonAsync<JobResponse>(uri))!.Title);
    }

    private sealed class TestAuth : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.PathAndQuery;
            Assert.True(request.Headers.Contains("apikey"));
            if (path.EndsWith("/signup"))
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { id = Guid.NewGuid() }) };
            if (path.EndsWith("/user"))
            {
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                if (request.Method == HttpMethod.Put)
                    Assert.Contains("\"display_name\":\"Alex\"", await request.Content!.ReadAsStringAsync(ct));
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new
                    { id = Guid.NewGuid(), email = "alex@example.test", user_metadata = new { display_name = "Alex" } }) };
            }
            Assert.True(path.EndsWith("grant_type=password") || path.EndsWith("grant_type=refresh_token"));
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new
                { access_token = "test-access", refresh_token = "test-refresh", expires_in = 3600 }) };
        }
    }

    [Fact]
    public async Task SessionAndProfileContracts()
    {
        using var app = CreateApp();
        using var client = app.CreateClient();
        var body = new { email = "alex@example.test", password = Guid.NewGuid().ToString() };
        const string auth = "/api/v1/auth/";
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(auth + "register", body)).StatusCode);
        var login = await client.PostAsJsonAsync(auth + "login", body);
        Assert.Contains("test-access", await login.Content.ReadAsStringAsync());
        Assert.True(login.Headers.CacheControl?.NoStore);
        var refresh = await client.PostAsJsonAsync(auth + "refresh", new { refreshToken = "test-refresh" });
        Assert.Contains("test-refresh", await refresh.Content.ReadAsStringAsync());
        using var user = Login(app);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PutAsJsonAsync(auth + "me", new { displayName = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await user.PutAsJsonAsync(auth + "me", new { displayName = " Alex " })).StatusCode);
        Assert.Contains("Alex", await user.GetStringAsync(auth + "me"));
    }
}
