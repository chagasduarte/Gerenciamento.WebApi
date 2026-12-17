using System.Security.Claims;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Wealth;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class WealthEndpoints
{
    public static void MapWealth(this IEndpointRouteBuilder app)
    {
        var accounts = app.MapGroup("/api/accounts").RequireAuthorization();
        accounts.MapGet("", (ClaimsPrincipal p, ListAccounts u, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await u.ExecuteAsync(id, ct))));
        accounts.MapPost("", (SaveAccountRequest b, ClaimsPrincipal p, CreateAccount u, CancellationToken ct) =>
            Run(p, async id => Results.Created("/api/accounts", await u.ExecuteAsync(id, b.ToCommand(), ct))));
        accounts.MapPut("/{accountId:guid}", (Guid accountId, SaveAccountRequest b, ClaimsPrincipal p, UpdateAccount u, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await u.ExecuteAsync(id, accountId, b.ToCommand(), ct))));
        accounts.MapDelete("/{accountId:guid}", (Guid accountId, ClaimsPrincipal p, DeleteAccount u, CancellationToken ct) =>
            Run(p, async id => { await u.ExecuteAsync(id, accountId, ct); return Results.NoContent(); }));

        var investments = app.MapGroup("/api/investments").RequireAuthorization();
        investments.MapGet("", (ClaimsPrincipal p, ListInvestments u, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await u.ExecuteAsync(id, ct))));
        investments.MapPost("", (SaveInvestmentRequest b, ClaimsPrincipal p, CreateInvestment u, CancellationToken ct) =>
            Run(p, async id => Results.Created("/api/investments", await u.ExecuteAsync(id, b.ToCommand(), ct))));
        investments.MapPut("/{investmentId:guid}", (Guid investmentId, SaveInvestmentRequest b, ClaimsPrincipal p, UpdateInvestment u, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await u.ExecuteAsync(id, investmentId, b.ToCommand(), ct))));
        investments.MapDelete("/{investmentId:guid}", (Guid investmentId, ClaimsPrincipal p, DeleteInvestment u, CancellationToken ct) =>
            Run(p, async id => { await u.ExecuteAsync(id, investmentId, ct); return Results.NoContent(); }));

        app.MapGet("/api/net-worth", (ClaimsPrincipal p, GetNetWorth u, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await u.ExecuteAsync(id, ct)))).RequireAuthorization();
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

public sealed record SaveAccountRequest(string? Name, string? Type, decimal Balance)
{
    public SaveAccountCommand ToCommand() => new(Name, Type, Balance);
}

public sealed record SaveInvestmentRequest(string? Name, string? Type, string? Institution, decimal InvestedAmount, decimal CurrentValue)
{
    public SaveInvestmentCommand ToCommand() => new(Name, Type, Institution, InvestedAmount, CurrentValue);
}
