using Microsoft.EntityFrameworkCore;
using Foundation.Identity;

namespace Foundation.Notifications;

/// <summary>
/// Põe os avisos no jeito que a pessoa vê (a tela, o e-mail), com o texto do app e o nome de quem causou. Com
/// mais de um <see cref="INotificationRenderer"/> registrado (o do app e o de um pacote, como o das notas), cada
/// aviso fica com o texto do primeiro que souber escrevê-lo.
/// </summary>
public sealed class NotificationResponder
{
    private readonly IIdentityDbContext _identity;
    private readonly INotificationKinds _kinds;
    private readonly IReadOnlyList<INotificationRenderer> _renderers;

    public NotificationResponder(IIdentityDbContext identity, INotificationKinds kinds, IEnumerable<INotificationRenderer> renderers)
    {
        _identity = identity;
        _kinds = kinds;
        _renderers = [.. renderers];
    }

    public NotificationResponder(IIdentityDbContext identity, INotificationKinds kinds, INotificationRenderer renderer)
        : this(identity, kinds, [renderer])
    {
    }

    /// <summary>Escreve avisos já carregados do jeito que a tela mostra; os que o app não sabe mais escrever saem.</summary>
    public async Task<List<NotificationResponse>> RespondAsync(IReadOnlyList<Notification> notifications, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        if (notifications.Count == 0)
        {
            return [];
        }

        var actorIds = notifications.Where(notification => notification.ActorId is not null).Select(notification => notification.ActorId!.Value).Distinct().ToList();
        var actors = await _identity.Users
            .Where(user => actorIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.Name, cancellationToken);

        var rendered = await RenderAsync(
            [.. notifications.Select(notification => new NotificationToRender(
                notification.Id,
                notification.Kind,
                notification.Target,
                notification.Anchor,
                notification.ActorId,
                notification.ActorId is { } actorId ? actors.GetValueOrDefault(actorId) : null,
                notification.Count))],
            cancellationToken);

        return
        [
            .. notifications
                .Where(notification => rendered.ContainsKey(notification.Id))
                .Select(notification =>
                {
                    var text = rendered[notification.Id];
                    var actor = notification.ActorId is { } actorId && actors.TryGetValue(actorId, out var name)
                        ? new NotificationActorResponse(actorId, name)
                        : null;
                    return new NotificationResponse(
                        notification.Id,
                        notification.Kind,
                        _kinds.Find(notification.Kind)?.Topic ?? notification.Kind,
                        notification.Target,
                        notification.Anchor,
                        text.Title,
                        text.Body,
                        text.Path,
                        actor,
                        notification.Count,
                        notification.CreatedAt,
                        notification.LastOccurredAt,
                        notification.SeenAt,
                        notification.ReadAt,
                        notification.ArchivedAt);
                }),
        ];
    }

    /// <summary>Cada aviso com o texto do primeiro escritor que o souber escrever.</summary>
    private async Task<Dictionary<Guid, RenderedNotification>> RenderAsync(IReadOnlyList<NotificationToRender> notifications, CancellationToken cancellationToken)
    {
        var rendered = new Dictionary<Guid, RenderedNotification>();
        foreach (var renderer in _renderers)
        {
            var pending = rendered.Count == 0 ? notifications : [.. notifications.Where(notification => !rendered.ContainsKey(notification.Id))];
            if (pending.Count == 0)
            {
                break;
            }

            foreach (var (id, text) in await renderer.RenderAsync(pending, cancellationToken))
            {
                rendered.TryAdd(id, text);
            }
        }

        return rendered;
    }
}
