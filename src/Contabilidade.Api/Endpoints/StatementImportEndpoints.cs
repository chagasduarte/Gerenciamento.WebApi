using System.Security.Claims;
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
            Run(p, userId => useCase.ExecuteAsync(userId, body.Csv, body.PdfBase64, ct)));

        g.MapPost("", (StatementImportRequest body, ClaimsPrincipal p, ImportStatement useCase, CancellationToken ct) =>
            Run(p, userId => useCase.ExecuteAsync(userId,
                body.Items?.Select(i => new StatementItemCommand(i.Type, i.Description, i.Amount, i.Date, i.CategoryId)).ToList(), ct)));
    }

    private static async Task<IResult> Run<T>(ClaimsPrincipal p, Func<Guid, Task<T>> action)
    {
        var sub = p.FindFirstValue(ClaimTypes.NameIdentifier) ?? p.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var userId)) return Results.Unauthorized();
        try { return Results.Ok(await action(userId)); }
        catch (AuthException) { return Results.Unauthorized(); }
        catch (DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
    }
}

public sealed record StatementPreviewRequest(string? Csv, string? PdfBase64 = null);
public sealed record StatementItemRequest(string Type, string Description, decimal Amount, DateOnly Date, Guid? CategoryId);
public sealed record StatementImportRequest(List<StatementItemRequest>? Items);
