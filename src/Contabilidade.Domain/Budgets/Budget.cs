using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Budgets;

/// <summary>
/// Orçamento de um mês para uma categoria (ou subcategoria): teto de gastos nas despesas e meta nas receitas
/// (equivale à tabela `planejamento` do sistema antigo).
/// </summary>
public sealed class Budget : Entity<Guid>, IAggregateRoot
{
    public Guid UserId { get; private set; }
    public Guid CategoryId { get; private set; }
    public Guid? SubcategoryId { get; private set; }
    public CategoryType Type { get; private set; }
    public decimal Amount { get; private set; }
    /// <summary>Mês de referência (sempre o dia 1).</summary>
    public DateOnly Month { get; private set; }
    /// <summary>Id no sistema antigo (`planejamento.id`); permite reimportar sem duplicar.</summary>
    public int? LegacyId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Budget() { }

    public static Budget Create(Guid userId, Guid categoryId, Guid? subcategoryId, CategoryType type,
        decimal amount, DateOnly month, int? legacyId, DateTime now)
    {
        if (!Enum.IsDefined(type)) throw new DomainException("Tipo deve ser despesa ou receita.");
        var budget = new Budget
        {
            Id = Guid.NewGuid(), UserId = userId, CategoryId = categoryId, SubcategoryId = subcategoryId,
            Type = type, Month = new DateOnly(month.Year, month.Month, 1), LegacyId = legacyId, CreatedAt = now
        };
        budget.UpdateAmount(amount);
        return budget;
    }

    /// <summary>Na edição só o valor muda: categoria e subcategoria definem a linha.</summary>
    public void UpdateAmount(decimal amount)
    {
        if (amount <= 0 || amount > 1_000_000_000m) throw new DomainException("O valor deve ser maior que zero.");
        Amount = decimal.Round(amount, 2);
    }

    public void LinkLegacy(int legacyId) => LegacyId = legacyId;
}

public interface IBudgetRepository
{
    Task<List<Budget>> ListMonthAsync(Guid userId, DateOnly month, CategoryType type, CancellationToken ct);
    Task<List<Budget>> ListMonthAllAsync(Guid userId, DateOnly month, CancellationToken ct);
    Task<Budget?> GetAsync(Guid id, Guid userId, CancellationToken ct);
    Task<bool> ExistsAsync(Guid userId, DateOnly month, Guid categoryId, Guid? subcategoryId, CancellationToken ct);
    Task<Dictionary<int, Budget>> ImportedByLegacyIdAsync(Guid userId, CancellationToken ct);
    Task AddAsync(Budget budget, CancellationToken ct);
    void Remove(Budget budget);
    Task SaveChangesAsync(CancellationToken ct);
}
