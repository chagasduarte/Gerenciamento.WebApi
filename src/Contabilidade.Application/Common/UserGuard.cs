using Contabilidade.Application.Auth;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Common;

public static class UserGuard
{
    /// <summary>Só usuários com cadastro concluído usam os recursos do app.</summary>
    public static async Task EnsureRegisteredAsync(IUserRepository users, Guid userId, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct) ?? throw new AuthException("Usuário não encontrado.");
        if (!user.IsRegistered) throw new DomainException("Conclua seu cadastro antes de continuar.");
    }
}
