using System.Security.Claims;
using Contabilidade.Application.Auth;
using Contabilidade.Application.Categories;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Endpoints;

public static class CategoryEndpoints
{
    public static void MapCategories(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api").RequireAuthorization();

        g.MapGet("/categories", (ClaimsPrincipal p, ListCategories useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, ct))));

        g.MapPost("/categories", (SaveCategoryRequest body, ClaimsPrincipal p, CreateCategory useCase, CancellationToken ct) =>
            Run(p, async id =>
            {
                var created = await useCase.ExecuteAsync(id, body.ToCommand(), ct);
                return Results.Created($"/api/categories/{created.Id}", created);
            }));

        g.MapPut("/categories/{categoryId:guid}", (Guid categoryId, SaveCategoryRequest body, ClaimsPrincipal p, UpdateCategory useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, categoryId, body.ToCommand(), ct))));

        g.MapDelete("/categories/{categoryId:guid}", (Guid categoryId, ClaimsPrincipal p, DeleteCategory useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, categoryId, ct); return Results.NoContent(); }));

        g.MapPost("/categories/{categoryId:guid}/subcategories", (Guid categoryId, SaveSubcategoryRequest body, ClaimsPrincipal p, CreateSubcategory useCase, CancellationToken ct) =>
            Run(p, async id =>
            {
                var created = await useCase.ExecuteAsync(id, categoryId, body.ToCommand(), ct);
                return Results.Created($"/api/subcategories/{created.Id}", created);
            }));

        g.MapPut("/subcategories/{subcategoryId:guid}", (Guid subcategoryId, SaveSubcategoryRequest body, ClaimsPrincipal p, UpdateSubcategory useCase, CancellationToken ct) =>
            Run(p, async id => Results.Ok(await useCase.ExecuteAsync(id, subcategoryId, body.ToCommand(), ct))));

        g.MapDelete("/subcategories/{subcategoryId:guid}", (Guid subcategoryId, ClaimsPrincipal p, DeleteSubcategory useCase, CancellationToken ct) =>
            Run(p, async id => { await useCase.ExecuteAsync(id, subcategoryId, ct); return Results.NoContent(); }));
    }

    private static async Task<IResult> Run(ClaimsPrincipal principal, Func<Guid, Task<IResult>> action)
    {
        var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var userId)) return Results.Unauthorized();
        try { return await action(userId); }
        catch (AuthException) { return Results.Unauthorized(); }
        catch (AlreadyExistsException ex) { return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status409Conflict); }
        catch (ForbiddenException ex) { return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status403Forbidden); }
        catch (NotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
        catch (DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
    }
}

public sealed record SaveCategoryRequest(string Name, string Type, string? Color, string? Icon, string? Priority = null)
{
    public SaveCategoryCommand ToCommand() => new(Name, Type, Color, Icon, Priority);
}

public sealed record SaveSubcategoryRequest(string Name, string? Color, string? Icon)
{
    public SaveSubcategoryCommand ToCommand() => new(Name, Color, Icon);
}
