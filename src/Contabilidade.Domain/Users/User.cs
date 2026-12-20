using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Users;

public sealed class User : Entity<Guid>, IAggregateRoot
{
    public Email Email { get; private set; } = default!;
    public string Name { get; private set; } = default!;
    public string? PictureUrl { get; private set; }
    public ExternalLogin Login { get; private set; } = default!;

    private readonly List<ExternalLogin> _linkedLogins = [];
    /// <summary>Outros provedores vinculados à mesma conta (além de <see cref="Login"/>, o primeiro).</summary>
    public IReadOnlyCollection<ExternalLogin> LinkedLogins => _linkedLogins;
    public DateTime CreatedAt { get; private set; }
    public DateTime LastLoginAt { get; private set; }
    public Cpf? Cpf { get; private set; }
    public DateTime? TermsAcceptedAt { get; private set; }
    public DateTime? RegisteredAt { get; private set; }

    public bool IsRegistered => RegisteredAt is not null;

    private User() { }

    public static User RegisterFromExternalLogin(
        ExternalLogin login, Email email, string name, string? pictureUrl, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(name))
            name = email.Value;

        return new User
        {
            Id = Guid.NewGuid(),
            Login = login,
            Email = email,
            Name = name.Trim(),
            PictureUrl = pictureUrl,
            CreatedAt = now,
            LastLoginAt = now
        };
    }

    public bool HasLogin(ExternalLogin login) => Login == login || _linkedLogins.Contains(login);

    /// <summary>Vincula outro provedor a esta conta. Idempotente.</summary>
    public void LinkLogin(ExternalLogin login)
    {
        if (!HasLogin(login)) _linkedLogins.Add(login);
    }

    public void RegisterLogin(Email email, string name, string? pictureUrl, DateTime now)
    {
        // Depois do cadastro, nome e e-mail pertencem ao usuário e não são sobrescritos pelo provedor.
        if (!IsRegistered)
        {
            Email = email;
            if (!string.IsNullOrWhiteSpace(name)) Name = name.Trim();
        }
        PictureUrl = pictureUrl;
        LastLoginAt = now;
    }

    public void UpdateProfile(string name, Email email)
    {
        if (!IsRegistered) throw new DomainException("Conclua o cadastro antes de editar o perfil.");
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length < 2) throw new DomainException("O nome precisa ter pelo menos 2 caracteres.");
        if (trimmed.Length > 255) throw new DomainException("O nome é longo demais.");
        Name = trimmed;
        Email = email;
    }

    public void CompleteRegistration(string name, Email email, Cpf cpf, bool acceptedTerms, DateTime now)
    {
        if (IsRegistered) throw new DomainException("Cadastro já concluído.");
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length < 3)
            throw new DomainException("Informe seu nome completo.");
        if (!acceptedTerms) throw new DomainException("É necessário aceitar os termos.");

        Name = name.Trim();
        Email = email;
        Cpf = cpf;
        TermsAcceptedAt = now;
        RegisteredAt = now;
    }
}
