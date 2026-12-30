using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.Identity;

namespace Foundation.Assignment;

public static class AssignmentModelBuilderExtensions
{
    /// <summary>
    /// A tabela das regras (<c>assignment_rules</c>) no modelo do app, com chave para a empresa
    /// <typeparamref name="TTenant"/>. Uma regra por porta e recorte. A migration é gerada no app.
    /// </summary>
    public static ModelBuilder AddFoundationAssignment<TTenant>(this ModelBuilder modelBuilder)
        where TTenant : TenantBase
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<AssignmentRule>(builder =>
        {
            builder.ToTable("assignment_rules");
            builder.Property(rule => rule.EntryPoint).HasMaxLength(AssignmentRule.MaxEntryPointLength);
            builder.Property(rule => rule.Scope).HasMaxLength(AssignmentRule.MaxScopeLength);
            builder.HasOne<TTenant>().WithMany().HasForeignKey(rule => rule.TenantId).OnDelete(DeleteBehavior.Cascade);

            // Uma regra por porta e recorte (a da porta toda, com recorte nulo, também é uma só).
            builder.HasIndex(rule => new { rule.TenantId, rule.EntryPoint, rule.Scope })
                .IsUnique()
                .AreNullsDistinct(false);
        });

        return modelBuilder;
    }
}

/// <summary>
/// Ligação do responsável padrão no app. O contexto do app implementa <see cref="IAssignmentDbContext"/>
/// (tabela com <see cref="AssignmentModelBuilderExtensions.AddFoundationAssignment"/>), a identidade e os
/// avisos estão ligados (<see cref="IRolePermissions"/> e <c>INotifier</c>).
/// </summary>
public static class AssignmentDependencyInjection
{
    /// <summary>
    /// As regras (<see cref="AssignmentRules"/>), quem recebe (<see cref="AssignmentRouter"/>), os avisos de
    /// troca (<see cref="AssignmentNotices"/>) e a limpeza das regras de quem sai da empresa.
    /// <paramref name="configure"/> dá as portas de entrada e as permissões (a de gerenciar é obrigatória).
    /// </summary>
    public static IServiceCollection AddFoundationAssignment<TContext>(this IServiceCollection services, Action<AssignmentOptions> configure)
        where TContext : DbContext, IAssignmentDbContext
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<AssignmentOptions>()
            .Configure(configure)
            .Validate(options => !string.IsNullOrWhiteSpace(options.ManagePermission), "Assignment: dê a permissão de gerenciar as regras (ManagePermission).")
            .Validate(
                options => options.EntryPoints.Select(entryPoint => entryPoint.Id).Distinct(StringComparer.Ordinal).Count() == options.EntryPoints.Count,
                "Assignment: cada porta de entrada precisa de um id próprio.")
            .Validate(
                options => options.EntryPoints.All(entryPoint => entryPoint.Id.Length <= AssignmentRule.MaxEntryPointLength && !string.IsNullOrWhiteSpace(entryPoint.EligiblePermission)),
                "Assignment: id da porta com até 60 letras e permissão de quem recebe (EligiblePermission).")
            .ValidateOnStart();
        services.TryAddScoped<IAssignmentDbContext>(provider => provider.GetRequiredService<TContext>());
        services.TryAddScoped<AssignmentRouter>();
        services.TryAddScoped<AssignmentRules>();
        services.TryAddScoped<AssignmentNotices>();
        services.AddScoped<IMemberRemovalHook, AssignmentMemberRemoval>();
        return services;
    }

    /// <summary>Os recortes de uma porta de entrada (os canais, os funis), para a tela escolher.</summary>
    public static IServiceCollection AddAssignmentScopes<TSource>(this IServiceCollection services)
        where TSource : class, IAssignmentScopeSource
    {
        services.AddScoped<IAssignmentScopeSource, TSource>();
        return services;
    }
}

/// <summary>Quem sai da empresa deixa de receber: as regras com a pessoa caem e o que chega vai para a fila (ou para a regra da porta toda).</summary>
internal sealed class AssignmentMemberRemoval(IAssignmentDbContext db) : IMemberRemovalHook
{
    public async Task OnRemovingAsync(Guid userId, Guid removedBy, CancellationToken cancellationToken)
    {
        var rules = await db.AssignmentRules.Where(rule => rule.AssigneeId == userId).ToListAsync(cancellationToken);
        db.AssignmentRules.RemoveRange(rules);
    }
}
