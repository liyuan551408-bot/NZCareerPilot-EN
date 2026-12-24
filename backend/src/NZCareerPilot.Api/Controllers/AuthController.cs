using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace NZCareerPilot.Api.Controllers;

public sealed record Credentials([Required, EmailAddress] string Email, [Required] string Password, bool EmployerRegistration = false);
public sealed record RefreshRequest([Required] string RefreshToken);
public sealed record ProfileRequest([Required, StringLength(80)] string DisplayName);

[ApiController]
[Route("api/v1/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(IHttpClientFactory clients,NZCareerPilot.Api.Auth.WorkspaceAccess access) : ControllerBase
{
    [HttpPost("register")]
    public Task<IActionResult> Register(Credentials body, CancellationToken ct) =>
        Send(HttpMethod.Post, "signup", new { body.Email, body.Password,
            data = new { employer_registration = body.EmployerRegistration } }, ct);

    [HttpPost("login")]
    public Task<IActionResult> Login(Credentials body, CancellationToken ct) =>
        Send(HttpMethod.Post, "token?grant_type=password", new { body.Email, body.Password }, ct);

    [HttpPost("refresh")]
    public Task<IActionResult> Refresh(RefreshRequest body, CancellationToken ct) =>
        Send(HttpMethod.Post, "token?grant_type=refresh_token", new { refresh_token = body.RefreshToken }, ct);

    [Authorize, HttpGet("me")]
    public Task<IActionResult> Me(CancellationToken ct) => Send(HttpMethod.Get, "user", null, ct);

    [Authorize, HttpPut("me")]
    public Task<IActionResult> Update(ProfileRequest body, CancellationToken ct) =>
        Send(HttpMethod.Put, "user", new { data = new { display_name = body.DisplayName.Trim() } }, ct);

    private async Task<IActionResult> Send(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body != null)
            request.Content = JsonContent.Create(body);
        if (path == "user")
            request.Headers.Authorization = AuthenticationHeaderValue.Parse(Request.Headers.Authorization.ToString());

        try
        {
            using var response = await clients.CreateClient("SupabaseAuth").SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                if (status == 429) return Problem(statusCode: 429, title: "Try again later.");
                if (status >= 500 || status < 400) return Problem(statusCode: 502);
                if (path.StartsWith("token") || status == 401)
                    return Problem(statusCode: 401, title: "Invalid credentials or unconfirmed email.");
                return Problem(statusCode: 400, title: "Request rejected by Supabase Auth.");
            }

            var data = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (path == "user")
            {
                var name = data.TryGetProperty("user_metadata", out var meta)
                    && meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty("display_name", out var value)
                    && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                var role = await access.Resolve(ct);
                return Ok(new { id = data.GetProperty("id"), email = data.GetProperty("email"),
                    displayName = name, isAdmin = role == NZCareerPilot.Api.Auth.Workspace.Admin,
                    workspace = role.ToString(),
                    // This preference only opens the enrolment form. It grants no access.
                    employerRegistration = meta.ValueKind == JsonValueKind.Object
                        && meta.TryGetProperty("employer_registration", out var intent)
                        && intent.ValueKind == JsonValueKind.True });
            }
            if (path == "signup" && !data.TryGetProperty("access_token", out _))
                return Accepted(new { confirmationRequired = true });
            return Ok(new
            {
                accessToken = data.GetProperty("access_token"),
                refreshToken = data.GetProperty("refresh_token"),
                expiresIn = data.GetProperty("expires_in")
            });
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException)
        {
            return Problem(statusCode: 502);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Problem(statusCode: 504);
        }
    }
}
