using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.Application;

namespace Foundation.Audit;

public static class AuditModelBuilderExtensions
{
    /// <summary>A tabela <c>audit_entries</c> no modelo do app. A migration é gerada no app.</summary>
    public static ModelBuilder AddFoundationAudit(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<AuditEntry>(builder =>
        {
            builder.ToTable("audit_entries");
            builder.Property(entry => entry.Id).ValueGeneratedNever();
            builder.Property(entry => entry.Operation).HasConversion<string>().HasMaxLength(20);
            builder.Property(entry => entry.Action).HasMaxLength(AuditEntry.MaxActionLength);
            builder.Property(entry => entry.EntityType).HasMaxLength(AuditEntry.MaxTypeLength);
            builder.Property(entry => entry.EntityId).HasMaxLength(AuditEntry.MaxIdLength);
            builder.Property(entry => entry.RootType).HasMaxLength(AuditEntry.MaxTypeLength);
            builder.Property(entry => entry.RootId).HasMaxLength(AuditEntry.MaxIdLength);
            builder.Property(entry => entry.EntityLabel).HasMaxLength(AuditEntry.MaxNameLength);
            builder.Property(entry => entry.Changes).HasColumnType("jsonb");
            builder.Property(entry => entry.Details).HasColumnType("jsonb");
            builder.Property(entry => entry.Reason).HasMaxLength(AuditEntry.MaxReasonLength);
            builder.Property(entry => entry.ActorKind).HasMaxLength(20);
            builder.Property(entry => entry.ActorName).HasMaxLength(AuditEntry.MaxNameLength);
            builder.Property(entry => entry.Origin).HasMaxLength(AuditEntry.MaxNameLength);
            builder.Property(entry => entry.TraceId).HasMaxLength(64);

            // A auditoria de um registro com tudo o que pertence a ele, da mais nova para a mais antiga.
            builder.HasIndex(entry => new { entry.TenantId, entry.RootType, entry.RootId, entry.OccurredAt });
            // A de um registro só (um documento dentro da venda).
            builder.HasIndex(entry => new { entry.TenantId, entry.EntityType, entry.EntityId, entry.OccurredAt });
            // A tela geral: o que aconteceu na empresa, por período e por pessoa.
            builder.HasIndex(entry => new { entry.TenantId, entry.OccurredAt });
            builder.HasIndex(entry => new { entry.TenantId, entry.ActorId, entry.OccurredAt });
            // A tela geral aberta num tipo de operação (as exclusões, para restaurar): sem isto ela varre a
            // trilha inteira da empresa atrás das poucas linhas que interessam.
            builder.HasIndex(entry => new { entry.TenantId, entry.Operation, entry.OccurredAt });
        });

        return modelBuilder;
    }
}

/// <summary>
/// Ligação da auditoria no app. O contexto implementa <see cref="IAuditDbContext"/> (tabela com
/// <see cref="AuditModelBuilderExtensions.AddFoundationAudit"/>) e recebe o <see cref="AuditInterceptor"/>
/// por último na lista de interceptores.
/// </summary>
public static class AuditDependencyInjection
{
    /// <summary>
    /// O interceptor, o registro de ações (<see cref="AuditTrail"/>), a leitura (<see cref="AuditReader"/>)
    /// e o escopo (<see cref="AuditScope"/>). <paramref name="configure"/> dá os nomes, as raízes e o que
    /// fica de fora; a seção <c>Audit</c> liga e desliga (<c>Audit:Enabled</c>).
    /// </summary>
    public static IServiceCollection AddFoundationAudit<TContext>(this IServiceCollection services, Action<AuditOptions>? configure = null)
        where TContext : DbContext, IAuditDbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = services.AddOptions<AuditOptions>()
            .BindConfiguration(AuditOptions.SectionName)
            .Validate(audit => audit.MaxTextLength > 0, "Audit: MaxTextLength precisa ser maior que zero.")
            .ValidateOnStart();
        if (configure is not null)
        {
            options.Configure(configure);
        }

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<AuditModel>();
        services.TryAddScoped<AuditScope>();
        services.TryAddScoped<IAuditPersonNames>(provider => new UserAuditPersonNames(provider.GetRequiredService<TContext>()));
        services.TryAddScoped<IAuditActorProvider>(provider => new CurrentActorAuditProvider(
            provider.GetRequiredService<ICurrentActor>(),
            () => provider.GetService<IAuditPersonNames>(),
            provider.GetService<ActorScope>()));
        services.TryAddScoped<AuditInterceptor>();
        services.TryAddScoped<IAuditDbContext>(provider => provider.GetRequiredService<TContext>());
        services.TryAddScoped<AuditTrail>();
        services.TryAddScoped<AuditReferences>();
        services.TryAddScoped<AuditReader>();
        services.TryAddScoped<SoftDeleteScope>();
        services.TryAddScoped<AuditAnonymizer>();
        services.TryAddScoped<AuditRestorer>();
        return services;
    }

    /// <summary>
    /// No worker: mede a trilha (para o painel) e, com <c>Audit:Maintenance:RetentionDays</c>, tira o que passou do
    /// prazo. Sem prazo, só mede. Chame depois de <see cref="AddFoundationAudit{TContext}"/>.
    /// </summary>
    public static IServiceCollection AddFoundationAuditMaintenance(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<AuditMaintenanceOptions>()
            .BindConfiguration(AuditMaintenanceOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.TryAddScoped<AuditKeeper>();
        services.AddHostedService<AuditMaintenance>();
        return services;
    }
}
