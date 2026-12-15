using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Goals;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Goals;

/// <param name="ProgressPercent">0–100, pode passar de 100 se o guardado superar a meta.</param>
/// <param name="MonthsRemaining">Meses inteiros até o prazo (0 se já passou).</param>
/// <param name="MonthlyNeeded">Quanto guardar por mês para chegar lá; nulo se não há mais meses.</param>
public sealed record GoalDto(
    Guid Id, string Name, string Type, decimal TargetAmount, decimal MonthlyPlan, decimal SavedAmount, DateOnly Deadline,
    decimal ProgressPercent, decimal RemainingAmount, int MonthsRemaining, decimal? MonthlyNeeded);

public sealed record SaveGoalCommand(
    string? Name, string? Type, decimal TargetAmount, decimal? MonthlyPlan, decimal? SavedAmount, DateOnly Deadline);

internal static class GoalMapper
{
    public static GoalDto ToDto(Goal g, DateOnly today) => new(g.Id, g.Name, g.Type, g.TargetAmount, g.MonthlyPlan, g.SavedAmount,
        g.Deadline, g.ProgressPercent, g.RemainingAmount, g.MonthsRemaining(today), g.MonthlyNeeded(today));
}

public sealed class ListGoals(IGoalRepository goals, IUserRepository users, IClock clock)
{
    public async Task<IReadOnlyList<GoalDto>> ExecuteAsync(Guid userId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow);
        return (await goals.ListAsync(userId, ct)).Select(g => GoalMapper.ToDto(g, today)).ToList();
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

public sealed class UpdateGoal(IGoalRepository goals, IUserRepository users, IClock clock)
{
    public async Task<GoalDto> ExecuteAsync(Guid userId, Guid id, SaveGoalCommand c, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var goal = await goals.GetAsync(id, userId, ct) ?? throw new NotFoundException("Objetivo não encontrado.");
        goal.Update(c.Name, c.Type, c.TargetAmount, c.MonthlyPlan ?? goal.MonthlyPlan, c.SavedAmount ?? goal.SavedAmount, c.Deadline);
        await goals.SaveChangesAsync(ct);
        return GoalMapper.ToDto(goal, DateOnly.FromDateTime(clock.UtcNow));
    }
}

/// <summary>"Guardar dinheiro": soma um aporte ao acumulado do objetivo.</summary>
public sealed class ContributeToGoal(IGoalRepository goals, IUserRepository users, IClock clock)
{
    public async Task<GoalDto> ExecuteAsync(Guid userId, Guid id, decimal amount, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var goal = await goals.GetAsync(id, userId, ct) ?? throw new NotFoundException("Objetivo não encontrado.");
        goal.Contribute(amount);
        await goals.SaveChangesAsync(ct);
        return GoalMapper.ToDto(goal, DateOnly.FromDateTime(clock.UtcNow));
    }
}

public sealed class DeleteGoal(IGoalRepository goals, IUserRepository users)
{
    public async Task ExecuteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var goal = await goals.GetAsync(id, userId, ct) ?? throw new NotFoundException("Objetivo não encontrado.");
        goals.Remove(goal);
        await goals.SaveChangesAsync(ct);
    }
}
