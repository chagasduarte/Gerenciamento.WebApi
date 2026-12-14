using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Contabilidade.Application.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Contabilidade.Infrastructure.Auth;

public sealed class GitHubOAuthProvider(HttpClient http, IOptions<GitHubOAuthOptions> options) : IOAuthProvider
{
    private readonly GitHubOAuthOptions _o = options.Value;

    public string Name => "github";

    public Uri BuildAuthorizationUrl(string state, string codeChallenge)
    {
        var url = QueryHelpers.AddQueryString("https://github.com/login/oauth/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = _o.ClientId,
            ["redirect_uri"] = _o.RedirectUri,
            ["scope"] = "read:user user:email",
            ["state"] = state,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256"
        });
        return new Uri(url);
    }

    public async Task<OAuthUserInfo> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken ct)
    {
        using var tokenReq = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/oauth/access_token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = _o.ClientId,
                ["client_secret"] = _o.ClientSecret,
                ["code"] = code,
                ["code_verifier"] = codeVerifier,
                ["redirect_uri"] = _o.RedirectUri
            })
        };
        tokenReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var tokenResp = await http.SendAsync(tokenReq, ct);
        tokenResp.EnsureSuccessStatusCode();
        var token = await tokenResp.Content.ReadFromJsonAsync<TokenResponse>(ct);
        if (string.IsNullOrEmpty(token?.AccessToken))
            throw new InvalidOperationException($"GitHub recusou o code: {token?.Error}");

        var user = await GetAsync<UserInfo>("https://api.github.com/user", token.AccessToken, ct);

        // O e-mail do perfil pode ser privado: usa o e-mail primário verificado.
        var email = user.Email;
        if (string.IsNullOrEmpty(email))
        {
            var emails = await GetAsync<List<EmailInfo>>("https://api.github.com/user/emails", token.AccessToken, ct);
            email = emails.FirstOrDefault(e => e is { Primary: true, Verified: true })?.Email;
        }
        if (string.IsNullOrEmpty(email))
            throw new InvalidOperationException("Conta do GitHub sem e-mail verificado.");

        return new OAuthUserInfo(user.Id.ToString(), email, user.Name ?? user.Login, user.AvatarUrl);
    }

    private async Task<T> GetAsync<T>(string url, string accessToken, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new("Bearer", accessToken);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("Contabilidade", "1.0"));
        using var resp = await http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<T>(ct) ?? throw new InvalidOperationException("Resposta vazia do GitHub.");
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("error")] string? Error);

    private sealed record UserInfo(
        [property: JsonPropertyName("id")] long Id,
        [property: JsonPropertyName("login")] string Login,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("email")] string? Email,
        [property: JsonPropertyName("avatar_url")] string? AvatarUrl);

    private sealed record EmailInfo(
        [property: JsonPropertyName("email")] string Email,
        [property: JsonPropertyName("primary")] bool Primary,
        [property: JsonPropertyName("verified")] bool Verified);
}

public sealed class OAuthProviderFactory(IEnumerable<IOAuthProvider> providers) : IOAuthProviderFactory
{
    public IOAuthProvider? Get(string name) =>
        providers.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
