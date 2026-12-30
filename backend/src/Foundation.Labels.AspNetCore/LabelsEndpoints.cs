using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Foundation.Web;

namespace Foundation.Labels.AspNetCore;

/// <summary>As rotas do catálogo de etiquetas, com as permissões de <see cref="LabelsOptions"/>.</summary>
public static class LabelsEndpoints
{
    /// <summary>
    /// <c>/labels</c> (catálogo, etiqueta solta, renomear, recolorir, tirar) e <c>/label-groups</c> (grupos e
    /// etiquetas de grupo), dentro do grupo da API. Pôr etiquetas num registro é rota do app, que sabe quem
    /// pode mexer no registro (com <see cref="ItemLabels"/>).
    /// </summary>
    public static IEndpointRouteBuilder MapFoundationLabels(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var options = routes.ServiceProvider.GetRequiredService<IOptions<LabelsOptions>>().Value;

        var labels = routes.MapGroup("/labels").WithTags("Labels");
        labels.MapGet("/", (LabelCatalog catalog, CancellationToken cancellationToken) => catalog.GetAsync(cancellationToken))
            .WithName("GetLabelCatalog")
            .WithSummary("Os escopos, os grupos e as etiquetas da empresa, com o uso de cada uma.")
            .Produces<LabelCatalogResponse>()
            .Require(options.ReadPermission);

        labels.MapPost("/", async (LabelInput body, LabelCatalog catalog, CancellationToken cancellationToken) =>
                (await catalog.CreateLabelAsync(body, null, cancellationToken)).ToOk())
            .WithName("CreateLabel")
            .WithSummary("Cria uma etiqueta solta (fora de grupo), na hora de etiquetar.")
            .ProducesLabel()
            .Require(options.WritePermission);

        labels.MapPut("/{labelId:guid}", async (Guid labelId, LabelInput body, LabelCatalog catalog, CancellationToken cancellationToken) =>
                (await catalog.UpdateLabelAsync(labelId, body, cancellationToken)).ToOk())
            .WithName("UpdateLabel")
            .WithSummary("Renomeia ou recolore a etiqueta, em todos os registros.")
            .ProducesLabel()
            .RequirePermission(options.ManagePermission);

        labels.MapDelete("/{labelId:guid}", async (Guid labelId, LabelCatalog catalog, CancellationToken cancellationToken) =>
                (await catalog.RemoveLabelAsync(labelId, cancellationToken)).ToNoContent())
            .WithName("RemoveLabel")
            .WithSummary("Tira a etiqueta da empresa e de todos os registros.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(options.ManagePermission);

        var groups = routes.MapGroup("/label-groups").WithTags("Labels").RequirePermission(options.ManagePermission);
        groups.MapPost("/", async (LabelGroupInput body, LabelCatalog catalog, CancellationToken cancellationToken) =>
                (await catalog.CreateGroupAsync(body, cancellationToken)).ToOk())
            .WithName("CreateLabelGroup")
            .WithSummary("Cria um grupo de etiquetas, com a regra dele.")
            .Produces<LabelGroupResponse>()
            .ProducesValidationProblem();

        groups.MapPut("/{groupId:guid}", async (Guid groupId, LabelGroupInput body, LabelCatalog catalog, CancellationToken cancellationToken) =>
                (await catalog.UpdateGroupAsync(groupId, body, cancellationToken)).ToOk())
            .WithName("UpdateLabelGroup")
            .WithSummary("Altera o nome ou a regra do grupo.")
            .Produces<LabelGroupResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        groups.MapDelete("/{groupId:guid}", async (Guid groupId, LabelCatalog catalog, CancellationToken cancellationToken) =>
                (await catalog.RemoveGroupAsync(groupId, cancellationToken)).ToNoContent())
            .WithName("RemoveLabelGroup")
            .WithSummary("Tira o grupo e as etiquetas dele (que saem dos registros).")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        groups.MapPost("/{groupId:guid}/labels", async (Guid groupId, LabelInput body, LabelCatalog catalog, CancellationToken cancellationToken) =>
                (await catalog.CreateLabelAsync(body, groupId, cancellationToken)).ToOk())
            .WithName("CreateGroupLabel")
            .WithSummary("Cria uma etiqueta dentro do grupo.")
            .ProducesLabel();

        return routes;
    }

    private static RouteHandlerBuilder ProducesLabel(this RouteHandlerBuilder builder) =>
        builder
            .Produces<LabelResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>A permissão, quando o app deu uma; senão basta estar logado na empresa.</summary>
    private static RouteHandlerBuilder Require(this RouteHandlerBuilder builder, string? permission) =>
        permission is null ? builder.RequireAuthorization() : builder.RequirePermission(permission);
}
