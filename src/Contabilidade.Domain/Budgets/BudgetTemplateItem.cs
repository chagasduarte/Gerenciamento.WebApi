using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Budgets;

/// <summary>
/// Linha do planejamento padrão do usuário: o modelo que é aplicado a cada mês
/// (categoria ou subcategoria + valor). Não tem mês: vale para qualquer um.
/// </summary>
public sealed class BudgetTemplateItem : Entity<Guid>, IAggregateRoot
{
    public Guid UserId { get; private set; }
    public Guid CategoryId { get; private set; }
    public Guid? SubcategoryId { get; private set; }
    public CategoryType Type { get; private set; }
    public decimal Amount { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private BudgetTemplateItem() { }

    public static BudgetTemplateItem Create(Guid userId, Guid categoryId, Guid? subcategoryId,
        CategoryType type, decimal amount, DateTime now)
    {
        if (!Enum.IsDefined(type)) throw new DomainException("Tipo deve ser despesa ou receita.");
        var item = new BudgetTemplateItem
        {
            Id = Guid.NewGuid(), UserId = userId, CategoryId = categoryId, SubcategoryId = subcategoryId,
            Type = type, CreatedAt = now
        };
        item.UpdateAmount(amount);
        return item;
    }

    public void UpdateAmount(decimal amount)
    {
        if (amount <= 0 || amount > 1_000_000_000m) throw new DomainException("O valor deve ser maior que zero.");
        Amount = decimal.Round(amount, 2);
    }
}

public interface IBudgetTemplateRepository
{
    Task<List<BudgetTemplateItem>> ListAsync(Guid userId, CancellationToken ct);
    /// <summary>Itens rastreados pelo contexto (para remover/alterar em lote).</summary>
    Task<List<BudgetTemplateItem>> ListForUpdateAsync(Guid userId, CancellationToken ct);
    Task<BudgetTemplateItem?> GetAsync(Guid id, Guid userId, CancellationToken ct);
    Task<bool> ExistsAsync(Guid userId, Guid categoryId, Guid? subcategoryId, CancellationToken ct);
    Task AddAsync(BudgetTemplateItem item, CancellationToken ct);
    void Remove(BudgetTemplateItem item);
    Task SaveChangesAsync(CancellationToken ct);
}
