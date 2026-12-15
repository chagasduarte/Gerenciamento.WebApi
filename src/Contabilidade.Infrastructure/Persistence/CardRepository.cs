using Contabilidade.Domain.Cards;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class CardRepository(AppDbContext db) : ICardRepository
{
    public async Task<List<Card>> ListByUserAsync(Guid userId, CancellationToken ct)
    {
        // SQLite não ordena por DateTime/decimal de forma confiável no servidor: ordena em memória.
        var list = await db.Cards.Where(c => c.UserId == userId).ToListAsync(ct);
        return list.OrderBy(c => c.CreatedAt).ToList();
    }

    public Task<Card?> GetAsync(Guid id, Guid userId, CancellationToken ct) =>
        db.Cards.FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, ct);

    public async Task AddAsync(Card card, CancellationToken ct) => await db.Cards.AddAsync(card, ct);

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
