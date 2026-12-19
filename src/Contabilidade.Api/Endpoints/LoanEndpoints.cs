using System.Security.Claims;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Loans;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class LoanEndpoints
{
    public static void MapLoans(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/loans").RequireAuthorization();

        g.MapGet("", (ClaimsPrincipal p, ListLoans useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, ct))));

        g.MapGet("/{loanId:guid}", (Guid loanId, ClaimsPrincipal p, GetLoan useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, loanId, ct))));

        g.MapPost("", (CreateLoanRequest b, ClaimsPrincipal p, CreateLoan useCase, CancellationToken ct) =>
            Run(p, async id => Results.Created("/api/loans",
                await useCase.ExecuteAsync(id, new(b.Institution, b.Principal, b.MonthlyRate, b.Installments, b.InstallmentAmount, b.FirstDueDate), ct))));

        g.MapDelete("/{loanId:guid}", (Guid loanId, ClaimsPrincipal p, DeleteLoan useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, loanId, ct); return Results.NoContent(); }));

        g.MapPost("/{loanId:guid}/installments/{installmentId:guid}/pay",
            (Guid loanId, Guid installmentId, PayInstallmentRequest b, ClaimsPrincipal p, PayLoanInstallment useCase, CancellationToken ct) =>
                Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, loanId, installmentId,
                    new(b.Discount ?? 0, b.Penalty ?? 0, b.Method, b.PaymentDate), ct))));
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

public sealed record CreateLoanRequest(
    string? Institution, decimal Principal, decimal MonthlyRate, int Installments, decimal InstallmentAmount, DateOnly FirstDueDate);
public sealed record PayInstallmentRequest(decimal? Discount, decimal? Penalty, string? Method, DateOnly? PaymentDate);
