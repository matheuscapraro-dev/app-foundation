using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.ServiceAuth;
using Foundation.Web;

namespace Foundation.RecordSearch.AspNetCore;

public static class RecordSearchRoutes
{
    /// <summary>Onde o app responde aos outros, em nome da pessoa que eles dizem.</summary>
    public const string Service = $"{ServiceAuthDefaults.PathPrefix}/v1/records/search";
}

public static class RecordSearchWebDependencyInjection
{
    /// <summary>
    /// Deixa este app perguntar a todos os que ele conhece (<c>ServiceAuth:Services</c>, que a infra escreve). App novo
    /// no ecossistema entra na busca sem mudar código aqui. Sem nenhum, a busca fica só no próprio app.
    /// </summary>
    public static IServiceCollection AddFoundationRecordSearchAcrossApps(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddOptions<ServiceAuthOptions>().BindConfiguration(ServiceAuthOptions.SectionName);
        services.AddHttpClient();
        // O app que ainda não tem fonte nenhuma também responde (vazio), em vez de não subir.
        services.TryAddScoped<RecordFinder>();
        services.TryAddScoped<OtherAppsRecordSearch>();
        foreach (var service in configuration.GetSection($"{ServiceAuthOptions.SectionName}:{nameof(ServiceAuthOptions.Services)}").GetChildren())
        {
            services.AddFoundationServiceClient(configuration, service.Key);
        }

        return services;
    }
}

/// <summary>As rotas da busca de registros.</summary>
public static class RecordSearchEndpoints
{
    /// <summary>
    /// No grupo da API da tela: <c>GET /records/search?q=</c> acha os registros deste app, e
    /// <c>GET /records/search/{app}?q=</c> pergunta a outro app em nome de quem está logado (uma chamada por app: o lento
    /// não segura os outros). Precisa de <see cref="RecordSearchWebDependencyInjection.AddFoundationRecordSearchAcrossApps"/>.
    /// </summary>
    public static RouteGroupBuilder MapFoundationRecordSearch(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var group = routes.MapGroup("/records/search").WithTags("RecordSearch").RequireAuthorization();

        group.MapGet("/", SearchHereAsync)
            .WithName("SearchRecords")
            .WithSummary("Os registros deste app pelo código ou pelo nome, só nos tipos que quem está logado pode ver.")
            .Produces<RecordSearchResponse>()
            .ProducesValidationProblem();

        group.MapGet("/{app}", async (string app, string? q, int? limit, OtherAppsRecordSearch others, CancellationToken cancellationToken) =>
                (await others.SearchAsync(app, q, limit, cancellationToken)).ToOk())
            .WithName("SearchRecordsInApp")
            .WithSummary("Os registros de outro app do ecossistema, com o acesso que a pessoa tem lá. Available falso: o app não respondeu ou ela não entra nele.")
            .Produces<RecordSearchResponse>()
            .ProducesValidationProblem();

        return group;
    }

    /// <summary>
    /// Na raiz do app: <c>GET /api/svc/v1/records/search?q=</c>, para os outros apps conhecidos, em nome da pessoa e com o
    /// papel dela aqui. Precisa de <c>AddFoundationServiceAuthentication</c>.
    /// </summary>
    public static RouteHandlerBuilder MapFoundationRecordSearchForApps(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        return routes.MapGet(RecordSearchRoutes.Service, SearchHereAsync).RequireAuthorization().ExcludeFromDescription();
    }

    private static async Task<IResult> SearchHereAsync(
        string? q,
        int? limit,
        RecordFinder search,
        IPermissionEvaluator permissions,
        HttpContext http,
        CancellationToken cancellationToken) =>
        (await search.SearchAsync(q, limit, permission => permissions.HasPermission(http.User, permission), cancellationToken)).ToOk();
}
