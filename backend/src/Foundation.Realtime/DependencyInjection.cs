using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.Identity;

namespace Foundation.Realtime;

/// <summary>
/// Ligação do stream no app. As tabelas entram no modelo com
/// <see cref="RealtimeModelBuilderExtensions.AddFoundationRealtime{TTenant}"/>; a API escuta com
/// <see cref="AddFoundationRealtimeFanOut"/> e transmite com o <c>MapFoundationStream</c> do pacote web; o
/// worker apaga os eventos vencidos com <see cref="AddFoundationRealtimePruning{TContext}"/>.
/// </summary>
public static class RealtimeDependencyInjection
{
    /// <summary>
    /// Publicar e ler o stream (<see cref="IRealtimePublisher"/>, <see cref="IRealtimeFeed"/>) no contexto
    /// <typeparamref name="TContext"/> do app, que também passa a dar a posição do stream ao "quem sou eu"
    /// (<see cref="IRealtimeCursor"/>), e a presença nos registros (<see cref="IRecordPresence"/>). Seção <see cref="RealtimeOptions.SectionName"/>.
    /// </summary>
    public static IServiceCollection AddFoundationRealtime<TContext>(this IServiceCollection services)
        where TContext : DbContext
    {
        services.AddOptions<RealtimeOptions>()
            .BindConfiguration(RealtimeOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<RealtimeHub>();
        services.TryAddSingleton<PresenceBoard>();
        services.TryAddScoped<RealtimeStore<TContext>>();
        services.TryAddScoped<IRealtimePublisher>(provider => provider.GetRequiredService<RealtimeStore<TContext>>());
        services.TryAddScoped<IRealtimeFeed>(provider => provider.GetRequiredService<RealtimeStore<TContext>>());

        services.TryAddScoped<IRecordPresence, RecordPresence<TContext>>();

        // A identidade registra uma posição que responde sempre zero (app sem stream): esta vence.
        services.Replace(ServiceDescriptor.Scoped<IRealtimeCursor>(provider => provider.GetRequiredService<RealtimeStore<TContext>>()));
        return services;
    }

    /// <summary>
    /// Escuta os avisos do banco e acorda as conexões desta instância. Ligue no processo que transmite
    /// o stream (a API), em qualquer número de instâncias.
    /// </summary>
    public static IServiceCollection AddFoundationRealtimeFanOut(this IServiceCollection services)
    {
        services.AddHostedService<RealtimeListener>();
        return services;
    }

    /// <summary>Apaga os eventos que passaram de <see cref="RealtimeOptions.Retention"/>. Ligue num processo só (o worker).</summary>
    public static IServiceCollection AddFoundationRealtimePruning<TContext>(this IServiceCollection services)
        where TContext : DbContext
    {
        services.AddHostedService<RealtimePruner<TContext>>();
        return services;
    }
}
