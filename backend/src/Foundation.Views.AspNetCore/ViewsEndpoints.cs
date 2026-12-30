using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Foundation.Web;

namespace Foundation.Views.AspNetCore;

/// <summary>As rotas das visões salvas, com as permissões de <see cref="ViewsOptions"/>.</summary>
public static class ViewsEndpoints
{
    /// <summary><c>/saved-views</c>: as visões de uma lista (<c>?board=</c>), guardar, renomear ou regravar e tirar.</summary>
    public static IEndpointRouteBuilder MapFoundationViews(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var options = routes.ServiceProvider.GetRequiredService<IOptions<ViewsOptions>>().Value;
        var group = routes.MapGroup("/saved-views").WithTags("Views");
        if (options.UsePermission is { } permission)
        {
            group.RequirePermission(permission);
        }
        else
        {
            group.RequireAuthorization();
        }

        group.MapGet("/", async (string board, SavedViewBook book, CancellationToken cancellationToken) =>
                (await book.ListAsync(board, cancellationToken)).ToOk())
            .WithName("ListSavedViews")
            .WithSummary("As visões de uma lista que a pessoa vê: as da equipe e as dela.")
            .Produces<IReadOnlyList<SavedViewResponse>>()
            .ProducesValidationProblem();

        group.MapPost("/", async (SavedViewInput body, SavedViewBook book, HttpContext http, CancellationToken cancellationToken) =>
                (await book.CreateAsync(body, CanManageShared(http, options), cancellationToken)).ToOk())
            .WithName("CreateSavedView")
            .WithSummary("Guarda os filtros de agora com um nome; da equipe só para quem cuida delas.")
            .Produces<SavedViewResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPut("/{viewId:guid}", async (Guid viewId, SavedViewUpdate body, SavedViewBook book, HttpContext http, CancellationToken cancellationToken) =>
                (await book.UpdateAsync(viewId, body, CanManageShared(http, options), cancellationToken)).ToOk())
            .WithName("UpdateSavedView")
            .WithSummary("Renomeia a visão ou guarda nela os filtros de agora.")
            .Produces<SavedViewResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{viewId:guid}", async (Guid viewId, SavedViewBook book, HttpContext http, CancellationToken cancellationToken) =>
                (await book.RemoveAsync(viewId, CanManageShared(http, options), cancellationToken)).ToNoContent())
            .WithName("RemoveSavedView")
            .WithSummary("Tira a visão.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return routes;
    }

    private static bool CanManageShared(HttpContext http, ViewsOptions options) =>
        http.RequestServices.GetRequiredService<IPermissionEvaluator>().HasPermission(http.User ?? new ClaimsPrincipal(), options.ManageSharedPermission);
}
