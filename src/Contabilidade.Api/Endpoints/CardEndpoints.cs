using System.Security.Claims;
using Contabilidade.Application.Abstractions;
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

        g.MapGet("/{cardId:guid}/invoice", (Guid cardId, int? year, int? month, ClaimsPrincipal p, GetCardInvoice useCase, IClock clock, CancellationToken ct) =>
            Run(p, async id =>
            {
                var today = DateOnly.FromDateTime(clock.UtcNow);
                var result = await useCase.ExecuteAsync(id, cardId, year ?? today.Year, month ?? today.Month, ct);
                return result is null ? Results.NotFound() : Results.Ok(result);
            }));

        g.MapPost("/{cardId:guid}/invoice/pay", (Guid cardId, PayInvoiceRequest body, ClaimsPrincipal p, PayCardInvoice useCase, CancellationToken ct) =>
            Run(p, async id => await useCase.ExecuteAsync(id, cardId, body.Year, body.Month, ct)
                ? Results.NoContent() : Results.NotFound()));

        g.MapPut("/purchases/{transactionId:guid}", (Guid transactionId, UpdatePurchaseRequest body, ClaimsPrincipal p, UpdateCardPurchase useCase, CancellationToken ct) =>
            Run(p, async id =>
            {
                await useCase.ExecuteAsync(id, transactionId, new(body.Description, body.Amount, body.CategoryId, body.SubcategoryId), ct);
                return Results.NoContent();
            }));

        g.MapDelete("/purchases/{transactionId:guid}", (Guid transactionId, ClaimsPrincipal p, DeleteCardPurchase useCase, CancellationToken ct) =>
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

public sealed record SaveCardRequest(string Name, decimal Limit, int InvoiceDay, int? DueDay, string? Brand, string? Color)
{
    public SaveCardCommand ToCommand() => new(Name, Limit, InvoiceDay, DueDay, Brand, Color);
}

public sealed record PayInvoiceRequest(int Year, int Month);

public sealed record UpdatePurchaseRequest(string Description, decimal Amount, Guid? CategoryId, Guid? SubcategoryId);
