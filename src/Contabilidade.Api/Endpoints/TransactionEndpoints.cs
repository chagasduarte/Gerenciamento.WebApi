using System.Security.Claims;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Transactions;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class TransactionEndpoints
{
    public static void MapTransactions(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/transactions").RequireAuthorization();

        g.MapGet("", (int? year, int? month, ClaimsPrincipal p, ListMonthTransactions useCase, CancellationToken ct) =>
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            return Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, year ?? today.Year, month ?? today.Month, ct)));
        });

        g.MapPost("", (CreateTransactionRequest body, ClaimsPrincipal p, CreateTransaction useCase, CancellationToken ct) =>
            Run(p, async id => Results.Created("/api/transactions", await useCase.ExecuteAsync(id, body.ToCommand(), ct))));

        g.MapPut("/{transactionId:guid}", (Guid transactionId, UpdateTransactionRequest body, ClaimsPrincipal p, UpdateTransaction useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, transactionId, body.ToCommand(), ct); return Results.NoContent(); }));

        g.MapPost("/{transactionId:guid}/settle", (Guid transactionId, SettleRequest? body, ClaimsPrincipal p, SettleTransaction useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, transactionId, body?.Amount, body?.LeaveRemainderPending ?? false, body?.PaymentDate, ct); return Results.NoContent(); }));

        g.MapPost("/{transactionId:guid}/skip", (Guid transactionId, ClaimsPrincipal p, SkipTransaction useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, transactionId, ct); return Results.NoContent(); }));

        g.MapGet("/{transactionId:guid}/advice", (Guid transactionId, ClaimsPrincipal p, EvaluateExpense useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, transactionId, ct))));

        g.MapDelete("/{transactionId:guid}", (Guid transactionId, ClaimsPrincipal p, DeleteTransaction useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, transactionId, ct); return Results.NoContent(); }));
    }

    private static async Task<IResult> Run(ClaimsPrincipal principal, Func<Guid, Task<IResult>> action)
    {
        var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var userId)) return Results.Unauthorized();
        try { return await action(userId); }
        catch (AuthException) { return Results.Unauthorized(); }
        catch (NotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
        catch (DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
    }
}

public sealed record CreateTransactionRequest(
    string Type, string Description, decimal Amount, DateOnly Date, string? Status,
    Guid? CategoryId, Guid? SubcategoryId, Guid? CardId, int? Installments, decimal? InstallmentAmount,
    string? Recurrence = null, DateOnly? RecurrenceEnd = null)
{
    public CreateTransactionCommand ToCommand() =>
        new(Type, Description, Amount, Date, Status, CategoryId, SubcategoryId, CardId, Installments, InstallmentAmount, Recurrence, RecurrenceEnd);
}

public sealed record UpdateTransactionRequest(
    string Type, string Description, decimal Amount, DateOnly Date, string Status, Guid? CategoryId, Guid? SubcategoryId,
    string? UpdateMode = null, DateOnly? SettledOn = null)
{
    public UpdateTransactionCommand ToCommand() => new(Type, Description, Amount, Date, Status, CategoryId, SubcategoryId, UpdateMode, SettledOn);
}

/// <param name="Amount">Valor realmente pago ou recebido (opcional).</param>
public sealed record SettleRequest(decimal? Amount, bool LeaveRemainderPending = false, DateOnly? PaymentDate = null);
