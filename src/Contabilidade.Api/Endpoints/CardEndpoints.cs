using System.Security.Claims;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Cards;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class CardEndpoints
{
    public static void MapCards(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/cards").RequireAuthorization();

        g.MapGet("/", (ClaimsPrincipal p, ListCards useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, ct))));

        g.MapPost("/", (SaveCardRequest body, ClaimsPrincipal p, CreateCard useCase, CancellationToken ct) =>
            Run(p, async id =>
            {
                var card = await useCase.ExecuteAsync(id, body.ToCommand(), ct);
                return Results.Created($"/api/cards/{card.Id}", card);
            }));

        g.MapPut("/{cardId:guid}", (Guid cardId, SaveCardRequest body, ClaimsPrincipal p, UpdateCard useCase, CancellationToken ct) =>
            Run(p, async id =>
            {
                var card = await useCase.ExecuteAsync(id, cardId, body.ToCommand(), ct);
                return card is null ? Results.NotFound() : Results.Ok(card);
            }));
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

public sealed record SaveCardRequest(string Name, decimal Limit, int InvoiceDay, int? DueDay, string? Brand, string? Color)
{
    public SaveCardCommand ToCommand() => new(Name, Limit, InvoiceDay, DueDay, Brand, Color);
}
