using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Foundation.Web;

namespace Foundation.Search.AspNetCore;

/// <summary>Os trechos achados.</summary>
public sealed record SearchResponse(IReadOnlyList<SearchHit> Items);

/// <summary>A rota da busca, para quem está logado numa empresa.</summary>
public static class SearchEndpoints
{
    /// <summary>
    /// <c>GET /search?q=&amp;limit=&amp;kind=</c>: busca no conteúdo escrito do app, só nos tipos cuja
    /// permissão quem está logado tem (<see cref="ISearchSource.Permission"/>). O app põe a permissão de
    /// uso dele no grupo devolvido, se quiser.
    /// </summary>
    public static RouteGroupBuilder MapFoundationSearch(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var group = routes.MapGroup("/search").WithTags("Search").RequireAuthorization();

        group.MapGet("/", async (string? q, int? limit, string[]? kind, ContentSearch search, HttpContext http, CancellationToken cancellationToken) =>
            {
                var evaluator = http.RequestServices.GetRequiredService<IPermissionEvaluator>();
                var result = await search.SearchAsync(
                    new SearchQuery(q ?? string.Empty, limit ?? SearchOptions.DefaultLimit, kind),
                    permission => evaluator.HasPermission(http.User, permission),
                    cancellationToken);
                return result.Match<IResult>(hits => TypedResults.Ok(new SearchResponse(hits)), ApiResults.Problem);
            })
            .WithName("SearchContent")
            .WithSummary("Busca pelo assunto, em linguagem natural, no que foi escrito no app; devolve trechos com o contexto e para onde levam.")
            .Produces<SearchResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return group;
    }
}
