namespace Contabilidade.Domain.Transactions;

public interface ITransactionRepository
{
    /// <summary>Lançamentos do usuário que podem ter data efetiva até <paramref name="until"/>.</summary>
    Task<List<Transaction>> ListUntilAsync(Guid userId, DateOnly until, CancellationToken ct);
    /// <summary>Lançamentos já importados, por id antigo (rastreados, para poderem ser atualizados).</summary>
    Task<Dictionary<int, Transaction>> ImportedByLegacyIdAsync(Guid userId, CancellationToken ct);
    Task AddRangeAsync(IEnumerable<Transaction> transactions, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}
