using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Foundation.Web;

namespace Foundation.Assignment.AspNetCore;

/// <summary>As rotas das regras de quem recebe, com as permissões de <see cref="AssignmentOptions"/>.</summary>
public static class AssignmentEndpoints
{
    /// <summary>
    /// <c>/assignment-rules</c>: ler as portas, os recortes e quem pode receber; pôr, trocar ou tirar o
    /// responsável de uma porta. Repassar e pegar um registro são rotas do app, que sabe quem pode mexer
    /// nele (com <see cref="AssignmentRouter"/> e <see cref="AssignmentNotices"/>).
    /// </summary>
    public static IEndpointRouteBuilder MapFoundationAssignment(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var options = routes.ServiceProvider.GetRequiredService<IOptions<AssignmentOptions>>().Value;

        var rules = routes.MapGroup("/assignment-rules").WithTags("Assignment");
        var read = rules.MapGet("/", (AssignmentRules catalog, CancellationToken cancellationToken) => catalog.GetAsync(cancellationToken))
            .WithName("GetAssignmentRules")
            .WithSummary("As portas de entrada do app, quem recebe em cada uma (e em cada recorte) e quem pode receber.")
            .Produces<AssignmentRulesResponse>();
        if (options.ReadPermission is null)
        {
            read.RequireAuthorization();
        }
        else
        {
            read.RequirePermission(options.ReadPermission);
        }

        rules.MapPut("/{entryPoint}", async (string entryPoint, AssignmentRuleInput body, AssignmentRules catalog, CancellationToken cancellationToken) =>
                (await catalog.SetAsync(entryPoint, body, cancellationToken)).ToOk())
            .WithName("SetAssignmentRule")
            .WithSummary("Põe, troca ou tira (pessoa nula) quem recebe na porta ou num recorte dela.")
            .Produces<AssignmentEntryPointResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(options.ManagePermission);

        return routes;
    }
}
