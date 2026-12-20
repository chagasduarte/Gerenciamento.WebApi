namespace Contabilidade.Infrastructure.Auth;

public sealed class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "contabilidade";
    public string Audience { get; set; } = "contabilidade";
    public string Key { get; set; } = "";
    public int ExpiresMinutes { get; set; } = 60 * 8;
}

public sealed class GitHubOAuthOptions
{
    public const string Section = "OAuth:GitHub";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    /// <summary>URL registrada no GitHub. Deve apontar para /api/auth/callback/github.</summary>
    public string RedirectUri { get; set; } = "";
}

public sealed class GoogleOAuthOptions
{
    public const string Section = "OAuth:Google";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    /// <summary>URL registrada no Google Cloud. Deve apontar para /api/auth/callback/google.</summary>
    public string RedirectUri { get; set; } = "";
}
