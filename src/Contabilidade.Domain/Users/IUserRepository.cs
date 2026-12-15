namespace Contabilidade.Domain.Users;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<User?> GetByEmailAsync(Email email, CancellationToken ct);
    Task<User?> GetByExternalLoginAsync(ExternalLogin login, CancellationToken ct);
    Task<bool> CpfInUseAsync(Cpf cpf, Guid exceptUserId, CancellationToken ct);
    Task AddAsync(User user, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}
