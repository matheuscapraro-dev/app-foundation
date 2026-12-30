using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.Application;

namespace Foundation.Persistence;

/// <summary>
/// Ligação da persistência no app. O contexto continua do app (<c>AddDbContext</c>), herdando de
/// <see cref="PlatformDbContext"/> e registrando os interceptores na ordem:
/// <see cref="EntityStampingInterceptor"/>, <see cref="SoftDeleteInterceptor"/> (quando há registro com
/// exclusão lógica), os do app, <see cref="DomainEventOutboxInterceptor"/>.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Empresa do escopo, carimbos e escuta do banco. O app registra o <see cref="ICurrentActor"/>
    /// (quem age na requisição ou no job).
    /// </summary>
    public static IServiceCollection AddFoundationPersistence(
        this IServiceCollection services,
        Action<PostgresListenerOptions>? configureListener = null)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<TenantContext>();
        services.TryAddScoped<ITenantContext>(provider => provider.GetRequiredService<TenantContext>());
        services.TryAddScoped<ActorScope>();
        services.TryAddScoped<EntityStampingInterceptor>();
        services.TryAddScoped<SoftDeleteScope>();
        services.TryAddScoped<SoftDeleteInterceptor>();

        var listener = services.AddOptions<PostgresListenerOptions>().ValidateDataAnnotations().ValidateOnStart();
        if (configureListener is not null)
        {
            listener.Configure(configureListener);
        }

        services.TryAddSingleton<PostgresListener>();
        return services;
    }

    /// <summary>
    /// Gravação dos eventos de domínio na outbox, com os eventos procurados nos assemblies do domínio do
    /// app. A tabela entra no modelo com <see cref="AddDomainEventOutbox(ModelBuilder)"/>.
    /// </summary>
    public static IServiceCollection AddDomainEventOutbox(this IServiceCollection services, params Assembly[] domainAssemblies)
    {
        if (domainAssemblies is not { Length: > 0 })
        {
            throw new ArgumentException("Informe o assembly do domínio onde moram os eventos.", nameof(domainAssemblies));
        }

        services.TryAddSingleton(TimeProvider.System);
        // Montado já no registro, não no primeiro uso: evento sem nome derruba a aplicação na partida.
        if (!services.Any(service => service.ServiceType == typeof(DomainEventRegistry)))
        {
            services.AddSingleton(new DomainEventRegistry(domainAssemblies));
        }
        services.TryAddScoped<ActorScope>();
        services.TryAddScoped<DomainEventOutboxInterceptor>();
        return services;
    }

    /// <summary>
    /// Entrega os eventos da outbox neste processo, configurado pela seção <paramref name="sectionName"/>
    /// (<see cref="DomainEventOutboxOptions"/>). Ligue no processo que deve entregar (o worker, ou a API
    /// sozinha em desenvolvimento) e desligue nos outros com <c>Enabled = false</c>.
    /// </summary>
    public static IServiceCollection AddDomainEventProcessing<TContext>(
        this IServiceCollection services,
        Action<DomainEventOutboxOptions>? configure = null,
        string sectionName = DomainEventOutboxOptions.SectionName)
        where TContext : DbContext
    {
        var options = services.AddOptions<DomainEventOutboxOptions>()
            .BindConfiguration(sectionName)
            .ValidateDataAnnotations()
            .Validate(
                outbox => outbox.NotificationChannel is null || PostgresNotify.IsValidIdentifier(outbox.NotificationChannel),
                "Outbox: NotificationChannel precisa ser [a-z_][a-z0-9_]*.")
            .ValidateOnStart();
        if (configure is not null)
        {
            options.PostConfigure(configure);
        }

        services.AddHostedService<DomainEventOutboxProcessor<TContext>>();
        return services;
    }

    /// <summary>A tabela da outbox de eventos de domínio no modelo do app (a migration é gerada no app).</summary>
    public static ModelBuilder AddDomainEventOutbox(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        return modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
    }
}
