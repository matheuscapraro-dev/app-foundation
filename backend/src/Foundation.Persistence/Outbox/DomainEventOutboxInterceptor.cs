using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Persistence;

/// <summary>
/// Transforma os eventos de domínio pendentes em linhas da outbox dentro do mesmo SaveChanges.
/// Assim o evento só existe se a mudança que o gerou foi confirmada (e vice-versa). Tira os eventos
/// dos agregados, então registre por último, depois do <see cref="EntityStampingInterceptor"/> (que
/// preenche a empresa) e de quem mais precise ler os eventos.
/// </summary>
public sealed class DomainEventOutboxInterceptor : SaveChangesInterceptor
{
    private readonly ITenantContext tenantContext;
    private readonly DomainEventRegistry registry;
    private readonly TimeProvider timeProvider;
    private readonly ActorScope? actors;
    private readonly ICurrentActor? actor;

    public DomainEventOutboxInterceptor(ITenantContext tenantContext, DomainEventRegistry registry, TimeProvider timeProvider)
    {
        this.tenantContext = tenantContext;
        this.registry = registry;
        this.timeProvider = timeProvider;
    }

    /// <summary>Com o autor: cada evento leva quem o causou, e quem o trata age em nome dele.</summary>
    public DomainEventOutboxInterceptor(
        ITenantContext tenantContext,
        DomainEventRegistry registry,
        TimeProvider timeProvider,
        ActorScope actors,
        ICurrentActor actor)
        : this(tenantContext, registry, timeProvider)
    {
        this.actors = actors;
        this.actor = actor;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Capture(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Capture(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Capture(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var aggregates = context.ChangeTracker
            .Entries<AggregateRoot>()
            .Select(entry => entry.Entity)
            .Where(aggregate => aggregate.DomainEvents.Count > 0)
            .ToList();

        if (aggregates.Count == 0)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var traceParent = Activity.Current?.Id;
        var causedBy = actors is not null && actor is not null && actors.CurrentOr(actor) is { } stamp
            ? JsonSerializer.Serialize(stamp, OutboxJson.Options)
            : null;
        var position = 0;

        foreach (var aggregate in aggregates)
        {
            var tenantId = (aggregate as ITenantOwned)?.TenantId ?? tenantContext.TenantId;

            foreach (var domainEvent in aggregate.DomainEvents)
            {
                var eventType = domainEvent.GetType();

                // Um microssegundo (a resolução do Postgres) entre um evento e o seguinte: a outbox
                // entrega por horário, e sem isso os eventos de um mesmo SaveChanges empatariam e
                // sairiam em ordem aleatória (ex.: "etapa mudou" antes de "registro criado").
                context.Add(new OutboxMessage(
                    registry.NameOf(eventType),
                    JsonSerializer.Serialize(domainEvent, eventType, OutboxJson.Options),
                    tenantId,
                    now.AddTicks(position++ * TimeSpan.TicksPerMicrosecond),
                    traceParent,
                    causedBy));
            }

            aggregate.ClearDomainEvents();
        }
    }
}
