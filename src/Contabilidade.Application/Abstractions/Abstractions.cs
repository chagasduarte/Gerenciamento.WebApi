namespace Contabilidade.Application.Abstractions;

public sealed record OAuthUserInfo(string Subject, string Email, string Name, string? PictureUrl);

/// <summary>Provedor OAuth 2.0 / OIDC (Authorization Code + PKCE).</summary>
public interface IOAuthProvider
{
    string Name { get; }
    Uri BuildAuthorizationUrl(string state, string codeChallenge);
    Task<OAuthUserInfo> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken ct);
}

public interface IOAuthProviderFactory
{
    IOAuthProvider? Get(string name);
}

public sealed record AccessToken(string Value, DateTime ExpiresAt);

public interface ITokenService
{
    AccessToken Issue(Guid userId, string email, string name);
}

public interface IClock
{
    DateTime UtcNow { get; }
}
