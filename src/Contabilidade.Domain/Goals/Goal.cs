using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Goals;

/// <summary>Objetivo financeiro: meta de valor, prazo, plano mensal e quanto já foi guardado (tabela `objetivos` do sistema antigo).</summary>
public sealed class Goal : Entity<Guid>, IAggregateRoot
{
    /// <summary>Maior valor aceito (limite da coluna NUMERIC(12,2) do sistema antigo).</summary>
    public const decimal MaxAmount = 9_999_999_999.99m;

    public Guid UserId { get; private set; }
    public string Name { get; private set; } = default!;
    public string Type { get; private set; } = default!;
    public decimal TargetAmount { get; private set; }
    public decimal MonthlyPlan { get; private set; }
    public decimal SavedAmount { get; private set; }
    public DateOnly Deadline { get; private set; }
    /// <summary>Arrecadação ativa: há saídas pendentes mensais geradas para este objetivo.</summary>
    public bool Collecting { get; private set; }
    /// <summary>Valor de cada saída mensal da arrecadação.</summary>
    public decimal CollectingAmount { get; private set; }
    /// <summary>Dia do mês em que cada saída vence (1–31; em meses curtos vale o último dia).</summary>
    public int CollectingDay { get; private set; }
    /// <summary>Id no sistema antigo; permite reimportar sem duplicar.</summary>
    public int? LegacyId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Goal() { }

    public static Goal Create(Guid userId, string? name, string? type, decimal target, decimal monthlyPlan,
        decimal saved, DateOnly deadline, int? legacyId, DateTime now)
    {
        var goal = new Goal { Id = Guid.NewGuid(), UserId = userId, LegacyId = legacyId, CreatedAt = now };
        goal.Update(name, type, target, monthlyPlan, saved, deadline);
        return goal;
    }

    public void Update(string? name, string? type, decimal target, decimal monthlyPlan, decimal saved, DateOnly deadline)
    {
        name = name?.Trim();
        type = type?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 255) throw new DomainException("Informe o nome do objetivo (até 255 caracteres).");
        if (string.IsNullOrEmpty(type) || type.Length > 50) throw new DomainException("Informe o tipo (até 50 caracteres).");
        if (target <= 0 || target > MaxAmount) throw new DomainException("A meta deve ser maior que zero.");
        if (monthlyPlan < 0 || monthlyPlan > MaxAmount) throw new DomainException("O plano por mês não pode ser negativo.");
        if (saved < 0 || saved > MaxAmount) throw new DomainException("O valor já guardado não pode ser negativo.");
        Name = name;
        Type = type;
        TargetAmount = decimal.Round(target, 2);
        MonthlyPlan = decimal.Round(monthlyPlan, 2);
        SavedAmount = decimal.Round(saved, 2);
        Deadline = deadline;
    }

    /// <summary>Soma um aporte ("Guardar dinheiro") ao acumulado.</summary>
    public void Contribute(decimal amount)
    {
        if (amount <= 0) throw new DomainException("O valor deve ser maior que zero.");
        if (decimal.Round(amount, 2) != amount) throw new DomainException("O valor deve ter no máximo 2 casas decimais.");
        if (amount > MaxAmount) throw new DomainException("Valor acima do limite permitido.");
        if (SavedAmount + amount > MaxAmount) throw new DomainException("O valor acumulado ultrapassaria o limite permitido.");
        SavedAmount += amount;
    }

    public void StartCollecting(decimal monthlyAmount, int day)
    {
        if (monthlyAmount <= 0 || monthlyAmount > MaxAmount) throw new DomainException("O valor mensal deve ser maior que zero.");
        if (day is < 1 or > 31) throw new DomainException("O dia do mês deve estar entre 1 e 31.");
        Collecting = true;
        CollectingAmount = decimal.Round(monthlyAmount, 2);
        CollectingDay = day;
    }

    public void StopCollecting() => Collecting = false;

    public decimal ProgressPercent => decimal.Round(SavedAmount / TargetAmount * 100m, 2);
    public decimal RemainingAmount => Math.Max(TargetAmount - SavedAmount, 0);

    /// <summary>Meses inteiros até o prazo (0 se já passou).</summary>
    public int MonthsRemaining(DateOnly today)
    {
        var months = (Deadline.Year - today.Year) * 12 + (Deadline.Month - today.Month);
        if (Deadline.Day < today.Day) months--;
        return Math.Max(months, 0);
    }

    /// <summary>Quanto guardar por mês para chegar na meta; nulo quando não há mais meses.</summary>
    public decimal? MonthlyNeeded(DateOnly today)
    {
        var months = MonthsRemaining(today);
        return months > 0 ? decimal.Round(RemainingAmount / months, 2) : null;
    }

    public void LinkLegacy(int legacyId) => LegacyId = legacyId;
}

public interface IGoalRepository
{
    Task<List<Goal>> ListAsync(Guid userId, CancellationToken ct);
    Task<Goal?> GetAsync(Guid id, Guid userId, CancellationToken ct);
    Task<Dictionary<int, Goal>> ImportedByLegacyIdAsync(Guid userId, CancellationToken ct);
    Task AddAsync(Goal goal, CancellationToken ct);
    void Remove(Goal goal);
    Task SaveChangesAsync(CancellationToken ct);
}
