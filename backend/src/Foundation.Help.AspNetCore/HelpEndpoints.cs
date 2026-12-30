using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Foundation.Web;

namespace Foundation.Help.AspNetCore;

/// <summary>As rotas da ajuda, para quem está logado numa empresa.</summary>
public static class HelpEndpoints
{
    /// <summary>
    /// <c>/help/setup</c> (os primeiros passos, com quem pode fazer cada um) e <c>/help/state</c> (ler e
    /// mudar o que a ajuda lembra de quem está logado). O app põe a permissão de uso dele no grupo devolvido.
    /// </summary>
    public static RouteGroupBuilder MapFoundationHelp(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var group = routes.MapGroup("/help").WithTags("Help").RequireAuthorization();

        group.MapGet("/setup", (HelpBook book, HttpContext http, CancellationToken cancellationToken) =>
            {
                var evaluator = http.RequestServices.GetRequiredService<IPermissionEvaluator>();
                return book.SetupAsync(permission => evaluator.HasPermission(http.User, permission), cancellationToken);
            })
            .WithName("GetSetupProgress")
            .WithSummary("Os primeiros passos da empresa e de quem está logado, com o que já está pronto.")
            .Produces<SetupProgressResponse>();

        group.MapGet("/state", (HelpBook book, CancellationToken cancellationToken) => book.GetStateAsync(cancellationToken))
            .WithName("GetHelpState")
            .WithSummary("O que a ajuda lembra de quem está logado: o cartão de primeiros passos e as novidades vistas.")
            .Produces<HelpStateResponse>();

        group.MapPut("/state", async (UpdateHelpState body, HelpBook book, CancellationToken cancellationToken) =>
                (await book.UpdateStateAsync(body, cancellationToken)).ToOk())
            .WithName("UpdateHelpState")
            .WithSummary("Fecha o cartão de primeiros passos e/ou registra a última novidade vista.")
            .Produces<HelpStateResponse>()
            .ProducesValidationProblem();

        return group;
    }
}
