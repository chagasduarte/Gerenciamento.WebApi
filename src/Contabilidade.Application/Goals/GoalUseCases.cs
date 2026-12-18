using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Goals;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Goals;

/// <param name="ProgressPercent">0–100, pode passar de 100 se o guardado superar a meta.</param>
/// <param name="MonthsRemaining">Meses inteiros até o prazo (0 se já passou).</param>
/// <param name="MonthlyNeeded">Quanto guardar por mês para chegar lá; nulo se não há mais meses.</param>
public sealed record GoalDto(
    Guid Id, string Name, string Type, decimal TargetAmount, decimal MonthlyPlan, decimal SavedAmount, DateOnly Deadline,
    decimal ProgressPercent, decimal RemainingAmount, int MonthsRemaining, decimal? MonthlyNeeded,
    bool Collecting = false, decimal CollectingAmount = 0, int CollectingDay = 0, int PendingCount = 0, DateOnly? NextDueDate = null);

public sealed record SaveGoalCommand(
    string? Name, string? Type, decimal TargetAmount, decimal? MonthlyPlan, decimal? SavedAmount, DateOnly Deadline);

internal static class GoalMapper
{
    public static GoalDto ToDto(Goal g, DateOnly today, IReadOnlyCollection<Transaction>? pending = null)
    {
        var mine = pending?.Where(t => t.GoalId == g.Id).ToList() ?? [];
        return new(g.Id, g.Name, g.Type, g.TargetAmount, g.MonthlyPlan, g.SavedAmount,
            g.Deadline, g.ProgressPercent, g.RemainingAmount, g.MonthsRemaining(today), g.MonthlyNeeded(today),
            g.Collecting, g.CollectingAmount, g.CollectingDay, mine.Count, mine.Count == 0 ? null : mine.Min(t => t.Date));
    }
}

public sealed class ListGoals(IGoalRepository goals, ITransactionRepository transactions, IUserRepository users, IClock clock)
{
    public async Task<IReadOnlyList<GoalDto>> ExecuteAsync(Guid userId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var pending = await transactions.ListPendingForGoalAsync(userId, null, ct);
        return (await goals.ListAsync(userId, ct)).Select(g => GoalMapper.ToDto(g, today, pending)).ToList();
    }
}

public sealed class CreateGoal(IGoalRepository goals, IUserRepository users, IClock clock)
{
    public async Task<GoalDto> ExecuteAsync(Guid userId, SaveGoalCommand c, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var goal = Goal.Create(userId, c.Name, c.Type, c.TargetAmount, c.MonthlyPlan ?? 0, c.SavedAmount ?? 0, c.Deadline, null, clock.UtcNow);
        await goals.AddAsync(goal, ct);
        await goals.SaveChangesAsync(ct);
        return GoalMapper.ToDto(goal, DateOnly.FromDateTime(clock.UtcNow));
    }
}

public sealed class UpdateGoal(IGoalRepository goals, IUserRepository users, IClock clock, GoalCollection collection, ITransactionRepository transactions)
{
    public async Task<GoalDto> ExecuteAsync(Guid userId, Guid id, SaveGoalCommand c, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var goal = await goals.GetAsync(id, userId, ct) ?? throw new NotFoundException("Objetivo não encontrado.");
        goal.Update(c.Name, c.Type, c.TargetAmount, c.MonthlyPlan ?? goal.MonthlyPlan, c.SavedAmount ?? goal.SavedAmount, c.Deadline);
        // Meta, prazo ou guardado mudaram: as saídas pendentes são recalculadas (ou a arrecadação para, se a meta foi atingida).
        if (goal.Collecting) await collection.RebuildAsync(userId, goal, ct);
        await goals.SaveChangesAsync(ct);
        return GoalMapper.ToDto(goal, DateOnly.FromDateTime(clock.UtcNow), await transactions.ListPendingForGoalAsync(userId, goal.Id, ct));
    }
}

/// <summary>"Guardar dinheiro": soma um aporte ao acumulado do objetivo.</summary>
public sealed class ContributeToGoal(IGoalRepository goals, IUserRepository users, IClock clock, GoalCollection collection, ITransactionRepository transactions)
{
    public async Task<GoalDto> ExecuteAsync(Guid userId, Guid id, decimal amount, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var goal = await goals.GetAsync(id, userId, ct) ?? throw new NotFoundException("Objetivo não encontrado.");
        goal.Contribute(amount);
        await collection.StopIfReachedAsync(userId, goal, ct);
        await goals.SaveChangesAsync(ct);
        return GoalMapper.ToDto(goal, DateOnly.FromDateTime(clock.UtcNow), await transactions.ListPendingForGoalAsync(userId, goal.Id, ct));
    }
}

public sealed class DeleteGoal(IGoalRepository goals, IUserRepository users, GoalCollection collection)
{
    public async Task ExecuteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var goal = await goals.GetAsync(id, userId, ct) ?? throw new NotFoundException("Objetivo não encontrado.");
        await collection.PauseAsync(userId, goal, ct); // as saídas pagas ficam no histórico, sem vínculo
        goals.Remove(goal);
        await goals.SaveChangesAsync(ct);
    }
}

/// <summary>"Iniciar arrecadação": gera as saídas mensais pendentes do objetivo (ou recalcula, se já estava ativa).</summary>
public sealed class StartGoalCollection(IGoalRepository goals, ITransactionRepository transactions, IUserRepository users, IClock clock, GoalCollection collection)
{
    public async Task<GoalDto> ExecuteAsync(Guid userId, Guid id, decimal? amount, int? day, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var goal = await goals.GetAsync(id, userId, ct) ?? throw new NotFoundException("Objetivo não encontrado.");
        await collection.StartAsync(userId, goal, amount, day, ct);
        await goals.SaveChangesAsync(ct);
        return GoalMapper.ToDto(goal, DateOnly.FromDateTime(clock.UtcNow), await transactions.ListPendingForGoalAsync(userId, goal.Id, ct));
    }
}

/// <summary>"Pausar": remove todas as saídas pendentes do objetivo; as já pagas e o guardado continuam.</summary>
public sealed class PauseGoalCollection(IGoalRepository goals, ITransactionRepository transactions, IUserRepository users, IClock clock, GoalCollection collection)
{
    public async Task<GoalDto> ExecuteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var goal = await goals.GetAsync(id, userId, ct) ?? throw new NotFoundException("Objetivo não encontrado.");
        await collection.PauseAsync(userId, goal, ct);
        await goals.SaveChangesAsync(ct);
        return GoalMapper.ToDto(goal, DateOnly.FromDateTime(clock.UtcNow), await transactions.ListPendingForGoalAsync(userId, goal.Id, ct));
    }
}
