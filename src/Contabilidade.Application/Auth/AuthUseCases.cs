using Contabilidade.Application.Abstractions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Auth;

public sealed record UserDto(Guid Id, string Name, string Email, string? PictureUrl, bool Registered);

public sealed record LoginResult(AccessToken Token, UserDto User);

public sealed class AuthException(string message) : Exception(message);

/// <summary>Conclui o fluxo OAuth: troca o code, cria/atualiza o usuário e emite o token da aplicação.</summary>
public sealed class CompleteOAuthLogin(
    IOAuthProviderFactory providers,
    IUserRepository users,
    ITokenService tokens,
    IClock clock)
{
    public async Task<LoginResult> ExecuteAsync(
        string provider, string code, string codeVerifier, CancellationToken ct)
    {
        var oauth = providers.Get(provider) ?? throw new AuthException("Provedor não suportado.");
        var info = await oauth.ExchangeCodeAsync(code, codeVerifier, ct);

        var login = ExternalLogin.Create(oauth.Name, info.Subject);
        var email = Email.Create(info.Email);
        var now = clock.UtcNow;

        var user = await users.GetByExternalLoginAsync(login, ct);

        // Primeiro acesso por este provedor: se já existe conta com o mesmo e-mail (os provedores só
        // entregam e-mail verificado), vincula o provedor a ela em vez de criar uma conta vazia.
        if (user is null)
        {
            user = await users.GetByEmailAsync(email, ct);
            user?.LinkLogin(login);
        }

        if (user is null)
        {
            user = User.RegisterFromExternalLogin(login, email, info.Name, info.PictureUrl, now);
            await users.AddAsync(user, ct);
        }
        else
        {
            user.RegisterLogin(email, info.Name, info.PictureUrl, now);
        }
        await users.SaveChangesAsync(ct);

        var token = tokens.Issue(user.Id, user.Email.Value, user.Name);
        return new LoginResult(token, ToDto(user));
    }

    public static UserDto ToDto(User u) => new(u.Id, u.Name, u.Email.Value, u.PictureUrl, u.IsRegistered);
}

public sealed class GetCurrentUser(IUserRepository users)
{
    public async Task<UserDto?> ExecuteAsync(Guid id, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(id, ct);
        return user is null ? null : CompleteOAuthLogin.ToDto(user);
    }
}

public sealed record RegisterCommand(string Name, string Email, string Cpf, bool AcceptedTerms);

/// <summary>Conflito de unicidade (ex.: CPF já cadastrado).</summary>
public sealed class ConflictException(string message) : Exception(message);

public sealed class CompleteRegistration(IUserRepository users, IClock clock)
{
    public async Task<UserDto> ExecuteAsync(Guid userId, RegisterCommand cmd, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct) ?? throw new AuthException("Usuário não encontrado.");
        var cpf = Cpf.Create(cmd.Cpf);
        var email = Email.Create(cmd.Email);

        if (await users.CpfInUseAsync(cpf, userId, ct))
            throw new ConflictException("CPF já cadastrado.");

        user.CompleteRegistration(cmd.Name, email, cpf, cmd.AcceptedTerms, clock.UtcNow);
        await users.SaveChangesAsync(ct);
        return CompleteOAuthLogin.ToDto(user);
    }
}

public sealed record UpdateProfileCommand(string Name, string Email);

public sealed class UpdateProfile(IUserRepository users)
{
    public async Task<UserDto> ExecuteAsync(Guid userId, UpdateProfileCommand cmd, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct) ?? throw new AuthException("Usuário não encontrado.");
        var email = Email.Create(cmd.Email);

        var other = await users.GetByEmailAsync(email, ct);
        if (other is not null && other.Id != userId)
            throw new ConflictException("Este e-mail já está em uso por outra conta.");

        user.UpdateProfile(cmd.Name, email);
        await users.SaveChangesAsync(ct);
        return CompleteOAuthLogin.ToDto(user);
    }
}
