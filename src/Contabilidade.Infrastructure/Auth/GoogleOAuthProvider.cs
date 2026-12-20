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
            ["code_challenge_method"] = "S256"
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
                ["redirect_uri"] = _o.RedirectUri,
                ["grant_type"] = "authorization_code"
            }), ct);
        tokenResp.EnsureSuccessStatusCode();
        var token = await tokenResp.Content.ReadFromJsonAsync<TokenResponse>(ct);
        if (string.IsNullOrEmpty(token?.AccessToken))
            throw new InvalidOperationException($"Google recusou o code: {token?.Error}");

        using var req = new HttpRequestMessage(HttpMethod.Get, "https://openidconnect.googleapis.com/v1/userinfo");
        req.Headers.Authorization = new("Bearer", token.AccessToken);
        using var resp = await http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var user = await resp.Content.ReadFromJsonAsync<UserInfo>(ct)
                   ?? throw new InvalidOperationException("Resposta vazia do Google.");

        if (string.IsNullOrEmpty(user.Email) || user.EmailVerified != true)
            throw new InvalidOperationException("Conta do Google sem e-mail verificado.");

        return new OAuthUserInfo(user.Sub, user.Email, user.Name ?? user.Email, user.Picture);
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("error")] string? Error);

    private sealed record UserInfo(
        [property: JsonPropertyName("sub")] string Sub,
        [property: JsonPropertyName("email")] string? Email,
        [property: JsonPropertyName("email_verified")] bool? EmailVerified,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("picture")] string? Picture);
}
