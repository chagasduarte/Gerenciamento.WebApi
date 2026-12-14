using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Users;

/// <summary>Identidade do usuário em um provedor OAuth (ex.: GitHub).</summary>
public sealed record ExternalLogin
{
    public string Provider { get; }
    public string Subject { get; }

    private ExternalLogin(string provider, string subject)
    {
        Provider = provider;
        Subject = subject;
    }

    public static ExternalLogin Create(string provider, string subject)
    {
        if (string.IsNullOrWhiteSpace(provider) || string.IsNullOrWhiteSpace(subject))
            throw new DomainException("Login externo inválido.");
        return new ExternalLogin(provider.Trim().ToLowerInvariant(), subject.Trim());
    }
}
