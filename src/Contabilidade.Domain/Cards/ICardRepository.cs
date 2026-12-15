namespace Contabilidade.Domain.Cards;

public interface ICardRepository
{
    Task<List<Card>> ListByUserAsync(Guid userId, CancellationToken ct);
    Task<Card?> GetAsync(Guid id, Guid userId, CancellationToken ct);
    Task AddAsync(Card card, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}
