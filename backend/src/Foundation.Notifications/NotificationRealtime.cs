using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Realtime;

namespace Foundation.Notifications;

/// <summary>Os eventos do stream das telas que os avisos publicam. O front do app inclui no contrato dele.</summary>
public static class NotificationRealtimeEvents
{
    /// <summary>Nasceu (ou somou motivo) um aviso para quem está vendo. Só chega ao destinatário.</summary>
    public const string Created = "notification.created";

    /// <summary>Os avisos de quem está vendo mudaram (lidos, vistos, retirados). Só chega ao destinatário.</summary>
    public const string Changed = "notifications.changed";

    /// <summary>Avisos que quem está vendo causou mudaram de estado (chegaram, foram vistos, lidos). Só chega a quem causou.</summary>
    public const string ReceiptsChanged = "notification.receipts_changed";
}

public sealed record NotificationCreatedRealtimePayload(Guid NotificationId);

/// <summary>Leva os avisos às telas abertas: o sino de quem recebe e o recibo de quem causou.</summary>
internal sealed class NotificationRealtimeNotifier(
    IRealtimePublisher publisher,
    INotificationsDbContext db,
    INotificationKinds kinds)
    : IDomainEventHandler<NotificationCreated>,
      IDomainEventHandler<NotificationRecurred>,
      IDomainEventHandler<NotificationsRead>,
      IDomainEventHandler<NotificationsSeen>,
      IDomainEventHandler<NotificationDelivered>
{
    public async Task Handle(NotificationCreated domainEvent, CancellationToken cancellationToken)
    {
        await publisher.PublishToUserAsync(domainEvent.RecipientId, NotificationRealtimeEvents.Created, new NotificationCreatedRealtimePayload(domainEvent.NotificationId), cancellationToken);
        await ReceiptsAsync([domainEvent.NotificationId], cancellationToken);
    }

    public Task Handle(NotificationRecurred domainEvent, CancellationToken cancellationToken) =>
        publisher.PublishToUserAsync(domainEvent.RecipientId, NotificationRealtimeEvents.Created, new NotificationCreatedRealtimePayload(domainEvent.NotificationId), cancellationToken);

    public async Task Handle(NotificationsRead domainEvent, CancellationToken cancellationToken)
    {
        await publisher.PublishToUserAsync(domainEvent.RecipientId, NotificationRealtimeEvents.Changed, new { }, cancellationToken);
        await ReceiptsAsync(domainEvent.NotificationIds, cancellationToken);
    }

    public async Task Handle(NotificationsSeen domainEvent, CancellationToken cancellationToken)
    {
        await publisher.PublishToUserAsync(domainEvent.RecipientId, NotificationRealtimeEvents.Changed, new { }, cancellationToken);
        await ReceiptsAsync(domainEvent.NotificationIds, cancellationToken);
    }

    public Task Handle(NotificationDelivered domainEvent, CancellationToken cancellationToken) =>
        ReceiptsAsync([domainEvent.NotificationId], cancellationToken);

    /// <summary>Quem causou um aviso de tipo com recibo (a menção) fica sabendo que ele andou.</summary>
    private async Task ReceiptsAsync(IReadOnlyList<Guid> notificationIds, CancellationToken cancellationToken)
    {
        var tracked = kinds.All.Where(kind => kind.TracksReceipts).Select(kind => kind.Name).ToList();
        if (tracked.Count == 0)
        {
            return;
        }

        var actors = await db.Notifications
            .AsNoTracking()
            .Where(notification => notificationIds.Contains(notification.Id) && notification.ActorId != null && tracked.Contains(notification.Kind))
            .Select(notification => notification.ActorId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var actor in actors)
        {
            await publisher.PublishToUserAsync(actor, NotificationRealtimeEvents.ReceiptsChanged, new { }, cancellationToken);
        }
    }
}
