using System.Security.Claims;
using Contabilidade.Application.Ai;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Budgets;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class BudgetEndpoints
{
    public static void MapBudgets(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/budgets").RequireAuthorization();

        g.MapGet("/summary", (int? year, int? month, string? type, ClaimsPrincipal p, GetBudgetSummary useCase, CancellationToken ct) =>
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            return Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, year ?? today.Year, month ?? today.Month, type, ct)));
        });

        g.MapPost("", (CreateBudgetRequest body, ClaimsPrincipal p, CreateBudget useCase, CancellationToken ct) =>
            Run(p, async id => Results.Created("/api/budgets",
                await useCase.ExecuteAsync(id, new(body.CategoryId, body.SubcategoryId, body.Amount, body.Year, body.Month), ct))));

        // Planejamento padrão: modelo aplicado a cada mês.
        g.MapGet("/template", (string? type, ClaimsPrincipal p, GetBudgetTemplate useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, type, ct))));

        g.MapPost("/template", (SaveTemplateItemRequest body, ClaimsPrincipal p, CreateTemplateItem useCase, CancellationToken ct) =>
            Run(p, async id => Results.Created("/api/budgets/template",
                await useCase.ExecuteAsync(id, new(body.CategoryId, body.SubcategoryId, body.Amount), ct))));

        g.MapPut("/template/{itemId:guid}", (Guid itemId, UpdateBudgetRequest body, ClaimsPrincipal p, UpdateTemplateItem useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, itemId, body.Amount, ct); return Results.NoContent(); }));

        g.MapDelete("/template/{itemId:guid}", (Guid itemId, ClaimsPrincipal p, DeleteTemplateItem useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, itemId, ct); return Results.NoContent(); }));

        // IA: só sugere (nada é gravado). O usuário revisa e confirma em PUT /template/expenses.
        g.MapPost("/ai-plan", (AiPlanRequest body, ClaimsPrincipal p, SuggestBudgetPlan useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, body.Income, ct))));

        g.MapPut("/template/expenses", (ReplaceTemplateRequest body, ClaimsPrincipal p, ReplaceExpenseTemplate useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id,
                (body.Lines ?? []).Select(l => new TemplateLineCommand(l.CategoryId, l.Amount)).ToList(), ct))));

        g.MapPost("/template/from-month", (ApplyTemplateRequest body, ClaimsPrincipal p, SaveMonthAsBudgetTemplate useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, body.Year, body.Month, ct))));

        g.MapPost("/apply-template", (ApplyTemplateRequest body, ClaimsPrincipal p, ApplyBudgetTemplate useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, body.Year, body.Month, ct))));

        g.MapPut("/{budgetId:guid}", (Guid budgetId, UpdateBudgetRequest body, ClaimsPrincipal p, UpdateBudget useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, budgetId, body.Amount, ct); return Results.NoContent(); }));

        g.MapDelete("/{budgetId:guid}", (Guid budgetId, ClaimsPrincipal p, DeleteBudget useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, budgetId, ct); return Results.NoContent(); }));
    }

    private static async Task<IResult> Run(ClaimsPrincipal principal, Func<Guid, Task<IResult>> action)
    {
        var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var userId)) return Results.Unauthorized();
        try { return await action(userId); }
        catch (AuthException) { return Results.Unauthorized(); }
        catch (AiException ex) { return Results.Json(new { error = ex.Message, code = ex.Code }, statusCode: ex.Status); }
        catch (AlreadyExistsException ex) { return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status409Conflict); }
        catch (NotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
        catch (DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
    }
}

public sealed record CreateBudgetRequest(Guid CategoryId, Guid? SubcategoryId, decimal Amount, int Year, int Month);
public sealed record AiPlanRequest(decimal Income);
public sealed record TemplateLineRequest(Guid CategoryId, decimal Amount);
public sealed record ReplaceTemplateRequest(List<TemplateLineRequest>? Lines);
public sealed record ApplyTemplateRequest(int Year, int Month);
public sealed record SaveTemplateItemRequest(Guid CategoryId, Guid? SubcategoryId, decimal Amount);
public sealed record UpdateBudgetRequest(decimal Amount);
