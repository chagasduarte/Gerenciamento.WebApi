using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Auth;

namespace Contabilidade.Api.Endpoints;

public static class AuthEndpoints
{
    public const string AccessCookie = "access_token";
    private const string FlowCookie = "oauth_flow";

    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth");

        // 1) Inicia o fluxo: gera state + PKCE e redireciona ao provedor.
        g.MapGet("/login/{provider}", (string provider, IOAuthProviderFactory providers, HttpContext http) =>
        {
            var oauth = providers.Get(provider);
            if (oauth is null) return Results.NotFound();

            var state = RandomToken(24);
            var verifier = RandomToken(48);
            var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

            http.Response.Cookies.Append(FlowCookie, $"{state}.{verifier}", new CookieOptions
            {
                HttpOnly = true,
                Secure = http.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                MaxAge = TimeSpan.FromMinutes(10),
                Path = "/api/auth"
            });
            return Results.Redirect(oauth.BuildAuthorizationUrl(state, challenge).ToString());
        });

        // 2) Callback do provedor: valida state, troca code, emite cookie de sessão.
        g.MapGet("/callback/{provider}", async (
            string provider, string? code, string? state, string? error,
            CompleteOAuthLogin useCase, IConfiguration config, HttpContext http, CancellationToken ct) =>
        {
            var front = config["Frontend:Url"] ?? "/";
            var flow = http.Request.Cookies[FlowCookie];
            http.Response.Cookies.Delete(FlowCookie, new CookieOptions { Path = "/api/auth" });

            if (error is not null || code is null || state is null || flow is null)
                return Results.Redirect($"{front}/login?error=oauth_denied");

            var parts = flow.Split('.', 2);
            if (parts.Length != 2 || !FixedEquals(parts[0], state))
                return Results.Redirect($"{front}/login?error=invalid_state");

            try
            {
                var result = await useCase.ExecuteAsync(provider, code, parts[1], ct);
                http.Response.Cookies.Append(AccessCookie, result.Token.Value, new CookieOptions
                {
                    HttpOnly = true,
                    Secure = http.Request.IsHttps,
                    SameSite = SameSiteMode.Lax,
                    Expires = result.Token.ExpiresAt,
                    Path = "/"
                });
                return Results.Redirect(front);
            }
            catch (Exception ex) when (ex is AuthException or HttpRequestException or InvalidOperationException
                                          or Contabilidade.Domain.Common.DomainException)
            {
                return Results.Redirect($"{front}/login?error=login_failed");
            }
        });

        g.MapGet("/me", async (ClaimsPrincipal principal, GetCurrentUser useCase, CancellationToken ct) =>
        {
            var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
            if (!Guid.TryParse(sub, out var id)) return Results.Unauthorized();
            var user = await useCase.ExecuteAsync(id, ct);
            return user is null ? Results.Unauthorized() : Results.Ok(user);
        }).RequireAuthorization();

        g.MapPost("/register", async (RegisterRequest body, ClaimsPrincipal principal,
            CompleteRegistration useCase, CancellationToken ct) =>
        {
            var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
            if (!Guid.TryParse(sub, out var id)) return Results.Unauthorized();
            try
            {
                var user = await useCase.ExecuteAsync(
                    id, new RegisterCommand(body.Name, body.Email, body.Cpf, body.AcceptedTerms), ct);
                return Results.Ok(user);
            }
            catch (ConflictException ex) { return Results.Conflict(new { error = ex.Message }); }
            catch (AuthException) { return Results.Unauthorized(); }
            catch (Contabilidade.Domain.Common.DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
        }).RequireAuthorization();

        g.MapPut("/me", async (UpdateProfileRequest body, ClaimsPrincipal principal,
            UpdateProfile useCase, CancellationToken ct) =>
        {
            var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
            if (!Guid.TryParse(sub, out var id)) return Results.Unauthorized();
            try
            {
                return Results.Ok(await useCase.ExecuteAsync(id, new UpdateProfileCommand(body.Name, body.Email), ct));
            }
            catch (ConflictException ex) { return Results.Conflict(new { error = ex.Message }); }
            catch (AuthException) { return Results.Unauthorized(); }
            catch (Contabilidade.Domain.Common.DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
        }).RequireAuthorization();

        g.MapPost("/logout", (HttpContext http) =>
        {
            http.Response.Cookies.Delete(AccessCookie, new CookieOptions { Path = "/" });
            return Results.NoContent();
        });
    }

    private static string RandomToken(int bytes) => Base64Url(RandomNumberGenerator.GetBytes(bytes));

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool FixedEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}

public sealed record RegisterRequest(string Name, string Email, string Cpf, bool AcceptedTerms);
public sealed record UpdateProfileRequest(string Name, string Email);
