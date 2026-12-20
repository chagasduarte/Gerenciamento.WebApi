using Contabilidade.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<User?> GetByEmailAsync(Email email, CancellationToken ct) =>
        db.Users.OrderBy(u => u.CreatedAt).FirstOrDefaultAsync(u => u.Email == email, ct);

    public Task<User?> GetByExternalLoginAsync(ExternalLogin login, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(
            u => (u.Login.Provider == login.Provider && u.Login.Subject == login.Subject)
              || u.LinkedLogins.Any(l => l.Provider == login.Provider && l.Subject == login.Subject), ct);

    public Task<bool> CpfInUseAsync(Cpf cpf, Guid exceptUserId, CancellationToken ct) =>
        db.Users.AnyAsync(u => u.Cpf == cpf && u.Id != exceptUserId, ct);

    public async Task AddAsync(User user, CancellationToken ct) => await db.Users.AddAsync(user, ct);

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
