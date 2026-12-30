using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Identity;
using Foundation.Realtime;

namespace Foundation.Labels;

/// <summary>Os eventos do stream das telas que as etiquetas publicam. O front do app inclui no contrato dele.</summary>
public static class LabelRealtimeEvents
{
    /// <summary>O catálogo mudou: as telas releem as etiquetas (nada vai junto).</summary>
    public const string Changed = "labels.changed";
}

public sealed record LabelsChangedRealtimePayload;

internal sealed class LabelRealtimeNotifier(IRealtimePublisher publisher, IOptions<LabelsOptions> options)
    : IDomainEventHandler<LabelCatalogChanged>
{
    public Task Handle(LabelCatalogChanged domainEvent, CancellationToken cancellationToken) =>
        publisher.PublishAsync(LabelRealtimeEvents.Changed, new LabelsChangedRealtimePayload(), options.Value.ReadPermission, cancellationToken);
}

public static class LabelsModelBuilderExtensions
{
    /// <summary>
    /// As tabelas das etiquetas (<c>label_groups</c>, <c>labels</c> e <c>label_assignments</c>) no modelo do
    /// app, com chave para a empresa <typeparamref name="TTenant"/>. A migration é gerada no app.
    /// </summary>
    public static ModelBuilder AddFoundationLabels<TTenant>(this ModelBuilder modelBuilder)
        where TTenant : TenantBase
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<LabelGroup>(builder =>
        {
            builder.ToTable("label_groups");
            builder.Property(group => group.Name).HasMaxLength(LabelGroup.MaxNameLength);
            builder.Property(group => group.Selection).HasConversion<string>().HasMaxLength(20);
            builder.PrimitiveCollection(group => group.Scopes).HasColumnType("text[]");
            builder.HasIndex(group => new { group.TenantId, group.Name });
            builder.HasOne<TTenant>().WithMany().HasForeignKey(group => group.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Label>(builder =>
        {
            builder.ToTable("labels");
            builder.Property(label => label.Name).HasMaxLength(Label.MaxNameLength);
            builder.Property(label => label.NormalizedName).HasMaxLength(Label.MaxNameLength);
            builder.Property(label => label.Color).HasConversion<string>().HasMaxLength(20);

            // Tirar o grupo leva as etiquetas dele (e, por elas, as marcações).
            builder.HasOne<LabelGroup>().WithMany().HasForeignKey(label => label.GroupId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne<TTenant>().WithMany().HasForeignKey(label => label.TenantId).OnDelete(DeleteBehavior.Cascade);

            // O nome não repete no mesmo grupo, nem entre as soltas (grupo nulo conta como um só).
            builder.HasIndex(label => new { label.TenantId, label.GroupId, label.NormalizedName })
                .IsUnique()
                .AreNullsDistinct(false);
        });

        modelBuilder.Entity<LabelAssignment>(builder =>
        {
            builder.ToTable("label_assignments");
            builder.HasKey(assignment => new { assignment.Scope, assignment.ItemId, assignment.LabelId });
            builder.Property(assignment => assignment.Scope).HasMaxLength(LabelAssignment.MaxScopeLength);
            builder.HasOne<Label>().WithMany().HasForeignKey(assignment => assignment.LabelId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne<TTenant>().WithMany().HasForeignKey(assignment => assignment.TenantId).OnDelete(DeleteBehavior.Cascade);

            // Filtrar uma lista por etiqueta: os registros de uma etiqueta.
            builder.HasIndex(assignment => new { assignment.TenantId, assignment.Scope, assignment.LabelId });
        });

        return modelBuilder;
    }
}

/// <summary>
/// Ligação das etiquetas no app. O contexto do app implementa <see cref="ILabelsDbContext"/> (tabelas com
/// <see cref="LabelsModelBuilderExtensions.AddFoundationLabels"/>), o tempo real está ligado e o app inclui
/// <c>typeof(Label).Assembly</c> nos assemblies de <c>AddDomainEventOutbox</c>.
/// </summary>
public static class LabelsDependencyInjection
{
    /// <summary>
    /// O catálogo (<see cref="LabelCatalog"/>), as regras (<see cref="LabelRules"/>), as marcações
    /// (<see cref="ItemLabels"/>) e o aviso às telas abertas. <paramref name="configure"/> dá os escopos e as
    /// permissões (a de gerenciar é obrigatória). Sem escopo, só as etiquetas soltas existem; o app soma os escopos conforme ganha listas.
    /// </summary>
    public static IServiceCollection AddFoundationLabels<TContext>(this IServiceCollection services, Action<LabelsOptions> configure)
        where TContext : DbContext, ILabelsDbContext
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<LabelsOptions>()
            .Configure(configure)
            .Validate(options => !string.IsNullOrWhiteSpace(options.ManagePermission), "Labels: dê a permissão de gerenciar as etiquetas (ManagePermission).")
            .Validate(options => options.MaxPerItem > 0, "Labels: MaxPerItem precisa ser maior que zero.")
            .ValidateOnStart();
        services.TryAddScoped<ILabelsDbContext>(provider => provider.GetRequiredService<TContext>());
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<LabelCatalog>();
        services.TryAddScoped<LabelRules>();
        services.TryAddScoped<ItemLabels>();
        services.AddScoped<IDomainEventHandler<LabelCatalogChanged>, LabelRealtimeNotifier>();
        return services;
    }

    /// <summary>Uma tabela do app com marcações de etiqueta, para o catálogo contar o uso.</summary>
    public static IServiceCollection AddLabelUsage<TUsage>(this IServiceCollection services)
        where TUsage : class, ILabelUsage
    {
        services.AddScoped<ILabelUsage, TUsage>();
        return services;
    }
}
