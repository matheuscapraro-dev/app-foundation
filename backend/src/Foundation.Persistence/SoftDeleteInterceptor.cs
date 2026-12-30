using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Persistence;

/// <summary>
/// A exclusão lógica: remover do contexto um <see cref="ISoftDeletable"/> não apaga a linha, marca quando
/// e quem (<see cref="ISoftDeletable.DeletedAt"/>, <see cref="ISoftDeletable.DeletedBy"/>), e o filtro
/// <see cref="QueryFilters.Deleted"/> a tira das consultas. O caso de uso continua chamando
/// <c>Remove</c>; para a linha sair de verdade, <see cref="SoftDeleteScope.Purge(object)"/> antes.
/// Registre depois do <see cref="EntityStampingInterceptor"/> e antes da auditoria.
/// </summary>
/// <remarks>
/// O que o EF já propagou a quem estava carregado no contexto (dependente apagado em cascata, chave
/// anulada) não é desfeito aqui: só os valores que moram na própria linha voltam. O caso de uso que
/// exclui não carrega os dependentes, e eles ficam como estão no banco.
/// </remarks>
public sealed class SoftDeleteInterceptor(
    SoftDeleteScope scope,
    ICurrentActor currentActor,
    TimeProvider timeProvider) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Mark(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Mark(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Mark(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var removed = context.ChangeTracker.Entries()
            .Where(entry => entry.State == EntityState.Deleted)
            .ToList();
        var kept = removed
            .Where(entry => entry.Entity is ISoftDeletable && !scope.IsPurged(entry.Entity))
            .ToList();
        if (kept.Count == 0)
        {
            return;
        }

        // Os valores compostos (owned) saíram junto com o dono: voltam com ele.
        var keptEntities = new HashSet<object>(kept.Select(entry => entry.Entity), ReferenceEqualityComparer.Instance);
        foreach (var part in removed.Where(entry => entry.Metadata.IsOwned()))
        {
            if (RootOwner(context, part) is { } owner && keptEntities.Contains(owner))
            {
                part.State = EntityState.Unchanged;
            }
        }

        var now = timeProvider.GetUtcNow();
        foreach (var entry in kept)
        {
            entry.State = EntityState.Unchanged;
            entry.Property(nameof(ISoftDeletable.DeletedAt)).CurrentValue = now;
            entry.Property(nameof(ISoftDeletable.DeletedBy)).CurrentValue = currentActor.UserId;
        }
    }

    /// <summary>O registro a que um valor composto pertence, achado pela chave entre o que o contexto rastreia.</summary>
    private static object? RootOwner(DbContext context, EntityEntry part)
    {
        var current = part;
        while (current.Metadata.FindOwnership() is { } ownership)
        {
            var dependent = current;
            var key = ownership.Properties.Select(property => dependent.Property(property.Name).OriginalValue).ToArray();
            var owner = context.ChangeTracker.Entries().FirstOrDefault(candidate =>
                candidate.Metadata.GetRootType() == ownership.PrincipalEntityType.GetRootType()
                && ownership.PrincipalKey.Properties
                    .Select(property => candidate.Property(property.Name).OriginalValue)
                    .SequenceEqual(key));
            if (owner is null)
            {
                return null;
            }

            current = owner;
        }

        return current.Entity;
    }
}

public static class SoftDeleteExtensions
{
    /// <summary>
    /// Restaura um registro excluído (lido com <c>IgnoreQueryFilters(QueryFilters.DeletedOnly)</c>): volta a
    /// aparecer nas consultas na próxima gravação. Quem excluiu e quando ficam na trilha de auditoria.
    /// </summary>
    public static void Restore(this DbContext context, ISoftDeletable entity)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(entity);
        var entry = context.Entry(entity);
        entry.Property(nameof(ISoftDeletable.DeletedAt)).CurrentValue = null;
        entry.Property(nameof(ISoftDeletable.DeletedBy)).CurrentValue = null;
    }
}
