using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Persistence;

/// <summary>
/// Base do contexto do app. Aplica as convenções da plataforma a toda entidade do modelo:
/// <list type="bullet">
/// <item>ids (UUID v7) gerados no domínio, nunca pelo banco;</item>
/// <item>eventos de domínio fora do mapeamento;</item>
/// <item><see cref="ITenantOwned"/> com o filtro <see cref="QueryFilters.Tenant"/> (só a empresa do escopo; sem
/// empresa, nenhuma linha) e, se <see cref="TenantEntityType"/> for dado, chave estrangeira para a empresa;</item>
/// <item><see cref="ISoftDeletable"/> com o filtro <see cref="QueryFilters.Deleted"/> (o excluído some das consultas).</item>
/// <item><see cref="TextSearch.Contains"/> nas consultas (busca sem maiúscula nem acento).</item>
/// </list>
/// O app chama <c>base.OnModelCreating</c> depois de aplicar as configurações dele, para as convenções
/// verem o modelo inteiro.
/// </summary>
public abstract class PlatformDbContext(DbContextOptions options, ITenantContext tenantContext) : DbContext(options)
{
    private static readonly MethodInfo ApplyTenantFilterMethod =
        typeof(PlatformDbContext).GetMethod(nameof(ApplyTenantFilter), BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static readonly MethodInfo ApplyDeletedFilterMethod =
        typeof(PlatformDbContext).GetMethod(nameof(ApplyDeletedFilter), BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>
    /// Lido a cada consulta (o EF trata membros do contexto como parâmetro), então vale a empresa do
    /// escopo no momento da execução, não a de quando o modelo foi montado.
    /// </summary>
    protected Guid? CurrentTenantId => tenantContext.TenantId;

    /// <summary>A entidade da empresa, para a chave estrangeira de <see cref="ITenantOwned.TenantId"/>. Nulo: sem chave.</summary>
    protected virtual Type? TenantEntityType => null;

    /// <summary>
    /// Conta os comandos de cada unidade de trabalho (<see cref="Diagnostics.DatabaseQueries"/>). O app que
    /// sobrescrever chama <c>base.OnConfiguring</c>.
    /// </summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        optionsBuilder.AddInterceptors(Diagnostics.DatabaseQueriesInterceptor.Instance);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.AddTextSearch();

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            var clrType = entityType.ClrType;

            if (typeof(Entity).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).Property(nameof(Entity.Id)).ValueGeneratedNever();
            }

            if (typeof(AggregateRoot).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).Ignore(nameof(AggregateRoot.DomainEvents));
            }

            if (typeof(ITenantOwned).IsAssignableFrom(clrType))
            {
                ApplyTenantFilterMethod.MakeGenericMethod(clrType).Invoke(this, [modelBuilder]);
            }

            // Só na raiz da hierarquia: filtro de consulta não vale em tipo derivado.
            if (typeof(ISoftDeletable).IsAssignableFrom(clrType) && entityType.BaseType is null)
            {
                ApplyDeletedFilterMethod.MakeGenericMethod(clrType).Invoke(null, [modelBuilder]);
            }
        }
    }

    private void ApplyTenantFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ITenantOwned
    {
        var entity = modelBuilder.Entity<TEntity>();
        entity.HasQueryFilter(QueryFilters.Tenant, row => row.TenantId == CurrentTenantId);

        if (TenantEntityType is { } tenantType && tenantType != typeof(TEntity))
        {
            entity.HasOne(tenantType)
                .WithMany()
                .HasForeignKey(nameof(ITenantOwned.TenantId))
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    private static void ApplyDeletedFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ISoftDeletable =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(QueryFilters.Deleted, row => row.DeletedAt == null);
}
