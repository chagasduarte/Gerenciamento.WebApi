using System.Security.Claims;
using Contabilidade.Application.Ai;
using Contabilidade.Application.Auth;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class AiEndpoints
{
    public static void MapAi(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/ai").RequireAuthorization();

        // Só sugere: nada é gravado. O usuário confirma e o front cria o lançamento.
        g.MapPost("/chat", async (AiChatRequest body, ClaimsPrincipal p, SuggestTransaction useCase, CancellationToken ct) =>
        {
            var sub = p.FindFirstValue(ClaimTypes.NameIdentifier) ?? p.FindFirstValue("sub");
            if (!Guid.TryParse(sub, out var userId)) return Results.Unauthorized();
            try { return Results.Ok(await useCase.ExecuteAsync(userId, body.Message, body.Base64Image, ct)); }
            catch (AuthException) { return Results.Unauthorized(); }
            catch (AiException ex) { return Results.Json(new { error = ex.Message, code = ex.Code }, statusCode: ex.Status); }
            catch (DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });

        // Agente: consulta os dados do usuário (somente leitura) e pode propor um lançamento, nunca grava.
        g.MapPost("/agent", async (AiAgentRequest body, ClaimsPrincipal p, AskAgent useCase, CancellationToken ct) =>
        {
            var sub = p.FindFirstValue(ClaimTypes.NameIdentifier) ?? p.FindFirstValue("sub");
            if (!Guid.TryParse(sub, out var userId)) return Results.Unauthorized();
            try { return Results.Ok(await useCase.ExecuteAsync(userId, body.Message, body.History, ct)); }
            catch (AuthException) { return Results.Unauthorized(); }
            catch (AiException ex) { return Results.Json(new { error = ex.Message, code = ex.Code }, statusCode: ex.Status); }
            catch (DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });
    }
}

public sealed record AiAgentRequest(string? Message, List<AgentTurn>? History);
public sealed record AiChatRequest(string? Message, string? Base64Image);
