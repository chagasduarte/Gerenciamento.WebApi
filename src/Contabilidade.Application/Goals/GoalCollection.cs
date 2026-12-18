using Contabilidade.Application.Abstractions;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Goals;
using Contabilidade.Domain.Transactions;

namespace Contabilidade.Application.Goals;

/// <summary>
/// Arrecadação de um objetivo: gera uma saída pendente por mês até o prazo (cada uma ligada ao objetivo, na categoria
/// "Investimentos"); pausar apaga as pendentes. Quem chama é responsável por salvar (tudo vai numa única gravação).
/// </summary>
public sealed class GoalCollection(ITransactionRepository transactions, IClock clock)
{
    public const int MaxMonths = 60;
    public const int DefaultDay = 5;
    /// <summary>Categoria de sistema "Investimentos": fica fora das despesas nas dicas de economia.</summary>
    private static readonly Guid CategoryId = SystemCatalog.CategoryId(8);

    /// <summary>Datas e valores das saídas: do mês atual até o prazo, sem passar do que falta para a meta.</summary>
    internal static List<(DateOnly Date, decimal Amount)> Plan(DateOnly today, DateOnly deadline, decimal remaining, decimal monthly, int day)
    {
        var plan = new List<(DateOnly, decimal)>();
        var month = new DateOnly(today.Year, today.Month, 1);
        for (var i = 0; i < MaxMonths && remaining > 0; i++, month = month.AddMonths(1))
        {
            var date = new DateOnly(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));
            if (date < today) continue;
            if (date > deadline) break;
            var amount = Math.Min(monthly, remaining);
            plan.Add((date, amount));
            remaining -= amount;
        }
        return plan;
    }

    /// <summary>Inicia (ou recalcula) a arrecadação. Sem valor, usa o plano mensal e, se for zero, o necessário até o prazo.</summary>
    public async Task StartAsync(Guid userId, Goal goal, decimal? amount, int? day, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var monthly = amount ?? (goal.MonthlyPlan > 0 ? goal.MonthlyPlan : goal.MonthlyNeeded(today) ?? 0m);
        if (monthly <= 0) throw new DomainException("Informe o valor mensal da arrecadação.");
        var chosenDay = day ?? (goal.CollectingDay > 0 ? goal.CollectingDay : DefaultDay);
        if (goal.RemainingAmount <= 0) throw new DomainException("Este objetivo já atingiu a meta.");
        if (Plan(today, goal.Deadline, goal.RemainingAmount, decimal.Round(monthly, 2), chosenDay).Count == 0)
            throw new DomainException("Não há data de vencimento até o prazo do objetivo. Ajuste o dia, o prazo ou o valor.");

        goal.StartCollecting(monthly, chosenDay); // valida valor e dia
        await RebuildAsync(userId, goal, ct);
    }

    /// <summary>Pausa: remove todas as saídas pendentes do objetivo (as pagas ficam).</summary>
    public async Task PauseAsync(Guid userId, Goal goal, CancellationToken ct)
    {
        goal.StopCollecting();
        await RemovePendingAsync(userId, goal.Id, ct);
    }

    /// <summary>Recria as pendentes conforme o estado atual do objetivo; se a meta foi atingida ou não há mais datas, para a arrecadação.</summary>
    public async Task RebuildAsync(Guid userId, Goal goal, CancellationToken ct)
    {
        await RemovePendingAsync(userId, goal.Id, ct);
        if (!goal.Collecting) return;

        var today = DateOnly.FromDateTime(clock.UtcNow);
        var plan = Plan(today, goal.Deadline, goal.RemainingAmount, goal.CollectingAmount, goal.CollectingDay);
        if (plan.Count == 0) { goal.StopCollecting(); return; }
        await transactions.AddRangeAsync(plan.Select(p =>
            Transaction.ForGoal(userId, goal.Id, goal.Name, p.Amount, p.Date, CategoryId, clock.UtcNow)).ToList(), ct);
    }

    /// <summary>Depois de um aporte: se a meta foi atingida, encerra a arrecadação e remove as pendentes.</summary>
    public async Task StopIfReachedAsync(Guid userId, Goal goal, CancellationToken ct)
    {
        if (!goal.Collecting || goal.RemainingAmount > 0) return;
        await PauseAsync(userId, goal, ct);
    }

    private async Task RemovePendingAsync(Guid userId, Guid goalId, CancellationToken ct)
    {
        foreach (var tx in await transactions.ListPendingForGoalAsync(userId, goalId, ct)) transactions.Remove(tx);
    }
}
