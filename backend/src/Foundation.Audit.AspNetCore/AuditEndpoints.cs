using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Foundation.Application.Paging;
using Foundation.Web;

namespace Foundation.Audit.AspNetCore;

/// <summary>
/// A regra de leitura do registro, que só o app conhece: a trilha mostra valores antigos, então quem não
/// pode abrir o registro não pode ler a auditoria dele. Sem implementação registrada, vale só a permissão.
/// </summary>
public interface IAuditAccess
{
    /// <param name="entityType">O nome estável do tipo (<c>deal</c>).</param>
    ValueTask<bool> CanReadAsync(string entityType, string entityId, CancellationToken cancellationToken);
}

/// <summary>A rota da trilha de auditoria, com a permissão de <see cref="AuditOptions.ReadPermission"/>.</summary>
public static class AuditEndpoints
{
    /// <summary>
    /// <c>GET /audit</c>, dentro do grupo da API: com <c>entityType</c> e <c>entityId</c>, a trilha de um
    /// registro; sem eles, a da empresa (a tela geral, onde aparecem as exclusões).
    /// </summary>
    public static IEndpointRouteBuilder MapFoundationAudit(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var permission = routes.ServiceProvider.GetRequiredService<IOptions<AuditOptions>>().Value.ReadPermission;
        if (string.IsNullOrWhiteSpace(permission))
        {
            throw new InvalidOperationException("Audit: dê a permissão de ler a trilha (ReadPermission) antes de ligar a rota.");
        }

        routes.MapGet("/audit", async (
                [AsParameters] AuditRequest request,
                AuditReader reader,
                AuditRestorer restorer,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                if (await Guard(request.EntityType, request.EntityId, http, cancellationToken) is { } refusal)
                {
                    return refusal;
                }

                var page = await reader.ListAsync(request.ToQuery(), cancellationToken);
                return Results.Ok(page with { Items = await restorer.MarkAsync(page.Items, Allowed(http), cancellationToken) });
            })
            .WithTags("Audit")
            .WithName("ListAuditEntries")
            .WithSummary("A trilha de auditoria de um registro (com o que pertence a ele) ou da empresa, da mudança mais nova para a mais antiga.")
            .Produces<PagedResult<AuditEntryResponse>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(permission);

        routes.MapGet("/audit/trail", async (
                [AsParameters] AuditTrailRequest request,
                AuditReader reader,
                AuditRestorer restorer,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                if (await Guard(request.EntityType, request.EntityId, http, cancellationToken) is { } refusal)
                {
                    return refusal;
                }

                var slice = await reader.ReadAsync(request.ToQuery(), request.Cursor, request.Limit ?? DefaultLimit, cancellationToken);
                return Results.Ok(slice with { Items = await restorer.MarkAsync(slice.Items, Allowed(http), cancellationToken) });
            })
            .WithTags("Audit")
            .WithName("ReadAuditTrail")
            .WithSummary("A trilha em fatias, da mais nova para a mais antiga, sem contar o total: é a que a tela usa.")
            .Produces<AuditSlice>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(permission);

        routes.MapGet("/audit/summary", async (
                [AsParameters] AuditTrailRequest request,
                AuditReader reader,
                HttpContext http,
                CancellationToken cancellationToken) =>
                await Guard(request.EntityType, request.EntityId, http, cancellationToken)
                ?? Results.Ok(await reader.SummarizeAsync(request.ToQuery(), cancellationToken)))
            .WithTags("Audit")
            .WithName("SummarizeAuditTrail")
            .WithSummary("O resumo de uma trilha (quantas linhas, de que tipos, de quem), para as abas e os filtros da tela.")
            .Produces<AuditSummary>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(permission);

        routes.MapPost("/audit/{entityType}/{entityId:guid}/restore", async (
                string entityType,
                Guid entityId,
                AuditRestorer restorer,
                HttpContext http,
                CancellationToken cancellationToken) =>
                (await restorer.RestoreAsync(entityType, entityId, Allowed(http), cancellationToken)).ToNoContent())
            .WithTags("Audit")
            .WithName("RestoreAuditedRecord")
            .WithSummary("Traz de volta um registro excluído, pelas regras do app; pede também a permissão do tipo.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequirePermission(permission);

        return routes;
    }

    private const int DefaultLimit = 40;

    /// <summary>Se quem chama tem a permissão, na hora em que o tipo do registro é conhecido.</summary>
    private static Func<string, bool> Allowed(HttpContext http)
    {
        var evaluator = http.RequestServices.GetRequiredService<IPermissionEvaluator>();
        return permission => evaluator.HasPermission(http.User, permission);
    }

    /// <summary>A recusa da consulta, se houver: id sem tipo, ou registro que a pessoa não pode abrir.</summary>
    private static async ValueTask<IResult?> Guard(string? entityType, string? entityId, HttpContext http, CancellationToken cancellationToken) =>
        await AuditGuard.CheckAsync(entityType, entityId, http.RequestServices, cancellationToken) switch
        {
            AuditRefusal.MissingType => Results.Problem("Informe o tipo do registro junto com o id.", statusCode: StatusCodes.Status400BadRequest),
            // O mesmo de um registro que não existe: a rota não confirma o que a pessoa não pode ver.
            AuditRefusal.NotFound => Results.Problem(statusCode: StatusCodes.Status404NotFound),
            _ => null,
        };
}

/// <summary>Os filtros da rota, pela query string.</summary>
/// <param name="Scope"><c>record</c> (padrão) traz também o que pertence ao registro; <c>entity</c>, só ele.</param>
public sealed record AuditRequest(
    string? EntityType,
    string? EntityId,
    string? Scope,
    Guid? ActorId,
    string? Field,
    AuditOperation? Operation,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int? Page,
    int? PageSize)
{
    internal AuditQuery ToQuery() => new(
        EntityType,
        EntityId,
        WholeRecord: !string.Equals(Scope, "entity", StringComparison.OrdinalIgnoreCase),
        ActorId,
        Field,
        Operation,
        From,
        To,
        Page ?? 1,
        PageSize ?? Paging.DefaultPageSize);
}

/// <summary>
/// Os filtros da trilha em fatias e do resumo. <paramref name="Parts"/> são os tipos, separados por vírgula
/// (as abas de um registro); <paramref name="Cursor"/> é o <c>next</c> da fatia anterior.
/// </summary>
public sealed record AuditTrailRequest(
    string? EntityType,
    string? EntityId,
    string? Parts,
    Guid? ActorId,
    string? ActorKind,
    string? Field,
    AuditOperation? Operation,
    DateTimeOffset? From,
    DateTimeOffset? To,
    string? Search,
    string? Cursor,
    int? Limit)
{
    internal AuditQuery ToQuery() => new(EntityType, EntityId, WholeRecord: true, ActorId, Field, Operation, From, To)
    {
        PartTypes = Parts?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        ActorKind = ActorKind,
        Search = Search,
    };
}
