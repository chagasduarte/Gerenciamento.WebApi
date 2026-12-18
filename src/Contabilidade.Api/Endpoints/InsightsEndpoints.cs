using System.Security.Claims;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Insights;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class InsightsEndpoints
{
    public static void MapInsights(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/insights").RequireAuthorization();

        g.MapGet("/savings", async (ClaimsPrincipal p, GetSavingsTips useCase, CancellationToken ct) =>
        {
            var sub = p.FindFirstValue(ClaimTypes.NameIdentifier) ?? p.FindFirstValue("sub");
            if (!Guid.TryParse(sub, out var userId)) return Results.Unauthorized();
            try { return Results.Ok(await useCase.ExecuteAsync(userId, ct)); }
            catch (AuthException) { return Results.Unauthorized(); }
            catch (DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });
    }
}
