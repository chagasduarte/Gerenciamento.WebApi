using System.Security.Claims;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Dashboard;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class DashboardEndpoints
{
    public static void MapDashboard(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/dashboard").RequireAuthorization();

        g.MapGet("/projection", (int? year, ClaimsPrincipal p, GetYearProjection useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, year ?? DateTime.UtcNow.Year, ct))));

        g.MapGet("/summary", (int? year, int? month, ClaimsPrincipal p, GetMonthSummary useCase, CancellationToken ct) =>
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            return Run(p, async id => Results.Ok(
                await useCase.ExecuteAsync(id, year ?? today.Year, month ?? today.Month, today, ct)));
        });
    }

    private static async Task<IResult> Run(ClaimsPrincipal principal, Func<Guid, Task<IResult>> action)
    {
        var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var userId)) return Results.Unauthorized();
        try { return await action(userId); }
        catch (AuthException) { return Results.Unauthorized(); }
        catch (DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
    }
}
