using System.Security.Claims;
using Contabilidade.Application.Ai;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Imports;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class StatementImportEndpoints
{
    public static void MapStatementImport(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/imports/statement").RequireAuthorization();

        // Só lê o CSV e sugere (nada é gravado); não usa IA, então os dados nunca saem do servidor.
        g.MapPost("/preview", (StatementPreviewRequest body, ClaimsPrincipal p, PreviewStatement useCase, CancellationToken ct) =>
            Run(p, userId => useCase.ExecuteAsync(userId, body.Csv, body.PdfBase64, ct, body.CardId)));

        // Categoriza com a IA local as descrições que ficaram sem categoria (em lotes pequenos, para dar progresso).
        g.MapPost("/categorize", (StatementCategorizeRequest body, ClaimsPrincipal p, CategorizeStatementItems useCase, CancellationToken ct) =>
            Run(p, userId => useCase.ExecuteAsync(userId, body.Items?.Select(i => new CategorizeItem(i.Description, i.Type)).ToList(), ct)));

        // Confirmar não grava na hora: entrega a importação à fila (RabbitMQ) e devolve um recibo para acompanhar.
        g.MapPost("", async (StatementImportRequest body, ClaimsPrincipal p, SubmitStatementImport useCase, CancellationToken ct) =>
        {
            var result = await RunResult(p, userId => useCase.ExecuteAsync(userId,
                body.Items?.Select(i => new StatementItemCommand(i.Type, i.Description, i.Amount, i.Date, i.CategoryId,
                    i.Card is null ? null : new CardPurchase(i.Card.CardId, i.Card.InvoiceMonth, i.Card.InstallmentNumber, i.Card.InstallmentTotal, i.Card.InvoicePaid))).ToList(), ct));
            return result;
        });

        g.MapGet("/jobs/{id:guid}", (Guid id, ClaimsPrincipal p, GetImportJob useCase, CancellationToken ct) =>
            Run(p, userId => useCase.ExecuteAsync(userId, id, ct)));
    }

    private static async Task<IResult> RunResult(ClaimsPrincipal p, Func<Guid, Task<ImportJobDto>> action)
    {
        var sub = p.FindFirstValue(ClaimTypes.NameIdentifier) ?? p.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var userId)) return Results.Unauthorized();
        try { var job = await action(userId); return Results.Accepted($"/api/imports/statement/jobs/{job.Id}", job); }
        catch (AuthException) { return Results.Unauthorized(); }
        catch (QueueUnavailableException ex) { return Results.Json(new { error = ex.Message, code = "FILA_INDISPONIVEL" }, statusCode: 503); }
        catch (DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
    }

    private static async Task<IResult> Run<T>(ClaimsPrincipal p, Func<Guid, Task<T>> action)
    {
        var sub = p.FindFirstValue(ClaimTypes.NameIdentifier) ?? p.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var userId)) return Results.Unauthorized();
        try { return Results.Ok(await action(userId)); }
        catch (AuthException) { return Results.Unauthorized(); }
        catch (AiException ex) { return Results.Json(new { error = ex.Message, code = ex.Code }, statusCode: ex.Status); }
        catch (NotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
        catch (DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
    }
}

public sealed record StatementPreviewRequest(string? Csv, string? PdfBase64 = null, Guid? CardId = null);
public sealed record StatementCardRequest(Guid CardId, DateOnly InvoiceMonth, int? InstallmentNumber = null, int? InstallmentTotal = null, bool InvoicePaid = false);
public sealed record StatementItemRequest(string Type, string Description, decimal Amount, DateOnly Date, Guid? CategoryId, StatementCardRequest? Card = null);
public sealed record StatementImportRequest(List<StatementItemRequest>? Items);
public sealed record StatementCategorizeItem(string Description, string Type);
public sealed record StatementCategorizeRequest(List<StatementCategorizeItem>? Items);
