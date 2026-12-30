using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Persistence;

/// <summary>
/// Última barreira do isolamento entre empresas na escrita: preenche a empresa de registros novos
/// e recusa qualquer gravação em dado de outra empresa. Também carimba criação/alteração e quem fez
/// (<see cref="IAuditable"/>, <see cref="IActorStamped"/>). Registre antes dos outros interceptores,
/// que dependem da empresa já preenchida.
/// </summary>
public sealed class EntityStampingInterceptor(
    ITenantContext tenantContext,
    ICurrentActor currentActor,
    TimeProvider timeProvider) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Stamp(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Stamp(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Stamp(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var userId = currentActor.UserId;

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            if (entry.Entity is ITenantOwned)
            {
                EnforceTenant(entry);
            }

            if (entry.Entity is IActorStamped && entry.State == EntityState.Added)
            {
                var actor = entry.Property(nameof(IActorStamped.ActorId));
                actor.CurrentValue ??= userId;
            }

            if (entry.Entity is IAuditable && entry.State != EntityState.Deleted)
            {
                if (entry.State == EntityState.Added)
                {
                    entry.Property(nameof(IAuditable.CreatedAt)).CurrentValue = now;
                    entry.Property(nameof(IAuditable.CreatedBy)).CurrentValue = userId;
                }

                entry.Property(nameof(IAuditable.UpdatedAt)).CurrentValue = now;
                entry.Property(nameof(IAuditable.UpdatedBy)).CurrentValue = userId;
            }
        }
    }

    private void EnforceTenant(EntityEntry entry)
    {
        var property = entry.Property(nameof(ITenantOwned.TenantId));
        var entityTenantId = (Guid)property.CurrentValue!;
        var scopeTenantId = tenantContext.TenantId;

        if (entry.State == EntityState.Added && entityTenantId == Guid.Empty)
        {
            property.CurrentValue = scopeTenantId ?? throw new InvalidOperationException(
                $"{entry.Metadata.DisplayName()} pertence a uma empresa, mas o escopo atual não tem empresa definida.");
            return;
        }

        if (entry.State == EntityState.Modified && property.IsModified)
        {
            throw new InvalidOperationException(
                $"{entry.Metadata.DisplayName()} não pode mudar de empresa.");
        }

        if (scopeTenantId is { } tenantId && entityTenantId != tenantId)
        {
            throw new InvalidOperationException(
                $"Tentativa de gravar {entry.Metadata.DisplayName()} de outra empresa.");
        }
    }
}
