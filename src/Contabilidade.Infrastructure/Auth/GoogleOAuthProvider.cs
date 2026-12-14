using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Contabilidade.Application.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Contabilidade.Infrastructure.Auth;

public sealed class GoogleOAuthProvider(HttpClient http, IOptions<GoogleOAuthOptions> options) : IOAuthProvider
{
    private readonly GoogleOAuthOptions _o = options.Value;

    public string Name => "google";

    public Uri BuildAuthorizationUrl(string state, string codeChallenge)
    {
        var url = QueryHelpers.AddQueryString("https://accounts.google.com/o/oauth2/v2/auth", new Dictionary<string, string?>
        {
            ["client_id"] = _o.ClientId,
            ["redirect_uri"] = _o.RedirectUri,
            ["response_type"] = "code",
            ["scope"] = "openid email profile",
            ["state"] = state,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
            ["prompt"] = "select_account"
        });
        return new Uri(url);
    }

    public async Task<OAuthUserInfo> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken ct)
    {
        using var tokenResp = await http.PostAsync("https://oauth2.googleapis.com/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = _o.ClientId,
                ["client_secret"] = _o.ClientSecret,
                ["code"] = code,
                ["code_verifier"] = codeVerifier,
                ["grant_type"] = "authorization_code",
                ["redirect_uri"] = _o.RedirectUri
            }), ct);
        tokenResp.EnsureSuccessStatusCode();
        var token = await tokenResp.Content.ReadFromJsonAsync<TokenResponse>(ct)
                    ?? throw new InvalidOperationException("Resposta de token vazia.");

        using var req = new HttpRequestMessage(HttpMethod.Get, "https://openidconnect.googleapis.com/v1/userinfo");
        req.Headers.Authorization = new("Bearer", token.AccessToken);
        using var infoResp = await http.SendAsync(req, ct);
        infoResp.EnsureSuccessStatusCode();
        var info = await infoResp.Content.ReadFromJsonAsync<UserInfo>(ct)
                   ?? throw new InvalidOperationException("Resposta userinfo vazia.");

        if (info.EmailVerified is false)
            throw new InvalidOperationException("E-mail do Google não verificado.");

        return new OAuthUserInfo(info.Sub, info.Email, info.Name ?? info.Email, info.Picture);
    }

    private sealed record TokenResponse([property: JsonPropertyName("access_token")] string AccessToken);

    private sealed record UserInfo(
        [property: JsonPropertyName("sub")] string Sub,
        [property: JsonPropertyName("email")] string Email,
        [property: JsonPropertyName("email_verified")] bool? EmailVerified,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("picture")] string? Picture);
}

public sealed class OAuthProviderFactory(IEnumerable<IOAuthProvider> providers) : IOAuthProviderFactory
{
    public IOAuthProvider? Get(string name) =>
        providers.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
