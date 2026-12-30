using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Foundation.Messaging;

/// <summary>
/// Liga a mensageria num app. O app registra a própria <c>INatsConnection</c> (com o usuário dele no
/// NATS) e acrescenta <see cref="MessagingTelemetry.Name"/> às fontes e medidores do OpenTelemetry.
/// </summary>
public static class MessagingServiceCollectionExtensions
{
    /// <summary>Publicador, streams do app criados na subida e as opções (seção <c>Messaging</c>).</summary>
    public static IServiceCollection AddFoundationMessaging(this IServiceCollection services, Action<MessagingOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<MessagingOptions>()
            .Configure(configure)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IEventPublisher, JetStreamEventPublisher>();
        services.TryAddSingleton<StreamProvisioner>();
        services.TryAddSingleton<StreamReadiness>();
        services.TryAddSingleton<DeadLetterStore>();
        services.TryAddSingleton<BusInspector>();
        services.AddHostedService<StreamProvisioningService>();
        return services;
    }

    /// <summary>Um consumidor durável, com o handler resolvido num escopo novo por mensagem.</summary>
    public static IServiceCollection AddEventConsumer<THandler>(this IServiceCollection services, ConsumerDefinition definition)
        where THandler : class, IMessageHandler
    {
        ArgumentNullException.ThrowIfNull(definition);
        services.TryAddScoped<CurrentMessage>();
        services.TryAddScoped<THandler>();
        services.AddSingleton<IHostedService>(provider =>
            ActivatorUtilities.CreateInstance<EventConsumerService<THandler>>(provider, definition));
        return services;
    }

    /// <summary>
    /// Métricas de quem lê o que o app publica: atraso de cada consumidor dos streams do app e mensagens
    /// do app na fila de falhas. Ligue num processo só (o worker).
    /// </summary>
    public static IServiceCollection AddBusMetrics(this IServiceCollection services, Action<BusMetricsOptions>? configure = null)
    {
        var builder = services.AddOptions<BusMetricsOptions>();
        if (configure is not null)
        {
            builder.Configure(configure);
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddHostedService<BusMetricsService>();
        return services;
    }

    /// <summary>O despachante da outbox do <typeparamref name="TContext"/> (que chamou <see cref="MessagingPersistence.AddMessagingTables"/>).</summary>
    public static IServiceCollection AddOutboxDispatcher<TContext>(this IServiceCollection services, Action<OutboxOptions>? configure = null)
        where TContext : DbContext
    {
        var builder = services.AddOptions<OutboxOptions>();
        if (configure is not null)
        {
            builder.Configure(configure);
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddHostedService<OutboxDispatcher<TContext>>();
        return services;
    }
}
