using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Foundation.Search;

/// <summary>
/// Ligação da busca no app: o contexto implementa <see cref="ISearchDbContext"/> (tabela com
/// <see cref="SearchModelBuilderExtensions.AddFoundationSearch"/>), o app registra uma fonte por tipo de
/// conteúdo (<see cref="AddSearchSource{TSource}"/>) e chama <see cref="SearchIndex.RefreshAsync"/> nos
/// handlers dos eventos dele. O modelo de embeddings vem de <c>Search:Embeddings</c> (sem chave, só por
/// palavras); a manutenção, de <see cref="AddFoundationSearchMaintenance"/>, no worker.
/// </summary>
public static class SearchDependencyInjection
{
    /// <summary>O índice (<see cref="SearchIndex"/>), a consulta (<see cref="ContentSearch"/>) e o modelo de embeddings.</summary>
    public static IServiceCollection AddFoundationSearch<TContext>(this IServiceCollection services)
        where TContext : DbContext, ISearchDbContext
    {
        services.AddOptions<EmbeddingOptions>()
            .BindConfiguration(EmbeddingOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Repete 429 e 5xx (respeitando Retry-After). A busca de quem pergunta corta antes, com prazo
        // próprio (ContentSearch); o lote da manutenção aguenta esperar.
        services.AddHttpClient(OpenAiCompatibleEmbedder.HttpClientName)
            .AddStandardResilienceHandler(resilience =>
            {
                resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(20);
                resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(60);
                resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
            });

        // TryAdd: as provas do app registram um modelo de mentira antes.
        services.TryAddSingleton<ITextEmbedder, OpenAiCompatibleEmbedder>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddMemoryCache();
        services.TryAddScoped<ISearchDbContext>(provider => provider.GetRequiredService<TContext>());
        services.TryAddScoped<SearchSources>();
        services.TryAddScoped<SearchSchema>();
        services.TryAddScoped<SearchIndex>();
        services.TryAddScoped<ContentSearch>();
        return services;
    }

    /// <summary>Um tipo de conteúdo do app na busca. Uma fonte por <see cref="ISearchSource.Kind"/>.</summary>
    public static IServiceCollection AddSearchSource<TSource>(this IServiceCollection services)
        where TSource : class, ISearchSource
    {
        services.AddScoped<ISearchSource, TSource>();
        return services;
    }

    /// <summary>
    /// Cuida do índice em segundo plano (respeitando <c>Search:Maintenance:Enabled</c>): indexa o que
    /// existia antes, calcula os vetores que faltam e limpa o que sumiu. Papel do worker; a API só liga
    /// isso em desenvolvimento.
    /// </summary>
    public static IServiceCollection AddFoundationSearchMaintenance(this IServiceCollection services)
    {
        services.AddOptions<SearchMaintenanceOptions>()
            .BindConfiguration(SearchMaintenanceOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<SearchMaintenance>();
        services.AddHostedService(provider => provider.GetRequiredService<SearchMaintenance>());
        return services;
    }
}
