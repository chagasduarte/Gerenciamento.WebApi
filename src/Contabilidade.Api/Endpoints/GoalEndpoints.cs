using System.Security.Claims;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Goals;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class GoalEndpoints
{
    public static void MapGoals(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/goals").RequireAuthorization();

        g.MapGet("", (ClaimsPrincipal p, ListGoals useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, ct))));

        g.MapPost("", (SaveGoalRequest b, ClaimsPrincipal p, CreateGoal useCase, CancellationToken ct) =>
            Run(p, async id => Results.Created("/api/goals", await useCase.ExecuteAsync(id, b.ToCommand(), ct))));

        g.MapPut("/{goalId:guid}", (Guid goalId, SaveGoalRequest b, ClaimsPrincipal p, UpdateGoal useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, goalId, b.ToCommand(), ct))));

        g.MapPost("/{goalId:guid}/contributions", (Guid goalId, ContributeRequest b, ClaimsPrincipal p, ContributeToGoal useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, goalId, b.Amount, ct))));

        g.MapPost("/{goalId:guid}/collecting/start", (Guid goalId, StartCollectionRequest? b, ClaimsPrincipal p, StartGoalCollection useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, goalId, b?.Amount, b?.Day, ct))));

        g.MapPost("/{goalId:guid}/collecting/pause", (Guid goalId, ClaimsPrincipal p, PauseGoalCollection useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, goalId, ct))));

        g.MapDelete("/{goalId:guid}", (Guid goalId, ClaimsPrincipal p, DeleteGoal useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, goalId, ct); return Results.NoContent(); }));
    }

    private static async Task<IResult> Run(ClaimsPrincipal principal, Func<Guid, Task<IResult>> action)
    {
        var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var userId)) return Results.Unauthorized();
        try { return await action(userId); }
        catch (AuthException) { return Results.Unauthorized(); }
        catch (AlreadyExistsException ex) { return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status409Conflict); }
        catch (NotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
        catch (DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
    }
}

public sealed record SaveGoalRequest(string? Name, string? Type, decimal TargetAmount, decimal? MonthlyPlan, decimal? SavedAmount, DateOnly Deadline)
{
    public SaveGoalCommand ToCommand() => new(Name, Type, TargetAmount, MonthlyPlan, SavedAmount, Deadline);
}
public sealed record ContributeRequest(decimal Amount);

/// <param name="Amount">Valor mensal (opcional: o plano do objetivo).</param>
/// <param name="Day">Dia do mês do vencimento (opcional: 5).</param>
public sealed record StartCollectionRequest(decimal? Amount, int? Day);
