using System.Security.Claims;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Reports;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class ReportEndpoints
{
    public static void MapReports(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/reports").RequireAuthorization();

        g.MapGet("/transactions", (DateOnly? from, DateOnly? to, ClaimsPrincipal p, GetReportTransactions useCase, CancellationToken ct) =>
            Run(p, async id =>
            {
                if (from is null || to is null) throw new DomainException("Informe as datas inicial e final.");
                return Results.Ok(await useCase.ExecuteAsync(id, from.Value, to.Value, ct));
            }));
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
