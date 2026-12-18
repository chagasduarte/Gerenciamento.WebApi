namespace Contabilidade.Domain.Transactions;

public interface ITransactionRepository
{
    /// <summary>Lançamentos do usuário que podem ter data efetiva até <paramref name="until"/>.</summary>
    Task<List<Transaction>> ListUntilAsync(Guid userId, DateOnly until, CancellationToken ct);
    /// <summary>Lançamentos cuja data efetiva cai no mês (a consulta é conservadora; o refinamento é em memória).</summary>
    Task<List<Transaction>> ListMonthAsync(Guid userId, int year, int month, CancellationToken ct);
    /// <summary>Lançamentos cuja data efetiva cai no intervalo (inclusive nas duas pontas).</summary>
    Task<List<Transaction>> ListRangeAsync(Guid userId, DateOnly from, DateOnly to, CancellationToken ct);
    /// <summary>Compras no cartão cuja data de pagamento (fatura) cai no intervalo; rastreadas para alteração.</summary>
    Task<List<Transaction>> ListCardInvoiceAsync(Guid userId, Guid cardId, DateOnly from, DateOnly to, CancellationToken ct);
    /// <summary>Todas as parcelas de uma compra parcelada (ou só a própria compra), rastreadas.</summary>
    Task<List<Transaction>> ListPurchaseAsync(Guid userId, Transaction anchor, CancellationToken ct);
    /// <summary>Total ainda não pago de compras no cartão (limite comprometido), por cartão.</summary>
    Task<Dictionary<Guid, decimal>> CommittedByCardAsync(Guid userId, CancellationToken ct);
    /// <summary>Todas as ocorrências (inclusive puladas) das séries recorrentes do usuário, rastreadas.</summary>
    Task<List<Transaction>> ListRecurringAsync(Guid userId, CancellationToken ct);
    /// <summary>Um lançamento do usuário, rastreado para alteração.</summary>
    Task<Transaction?> GetAsync(Guid id, Guid userId, CancellationToken ct);
    /// <summary>Saídas de arrecadação ainda pendentes de um objetivo (ou de todos, se <paramref name="goalId"/> for nulo), rastreadas.</summary>
    Task<List<Transaction>> ListPendingForGoalAsync(Guid userId, Guid? goalId, CancellationToken ct);
    void Remove(Transaction transaction);
    /// <summary>Lançamentos já importados, por id antigo (rastreados, para poderem ser atualizados).</summary>
    Task<Dictionary<int, Transaction>> ImportedByLegacyIdAsync(Guid userId, CancellationToken ct);
    Task AddRangeAsync(IEnumerable<Transaction> transactions, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}
