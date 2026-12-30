using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Identity;

namespace Foundation.Notifications;

/// <summary>
/// As regras de quem recebe e de como os motivos se juntam, num lugar só, para os handlers do app só
/// dizerem o que aconteceu. Não grava: o handler chama o <c>SaveChanges</c> do app, na transação dele.
/// </summary>
internal sealed class Notifier(
    INotificationsDbContext db,
    IIdentityDbContext identity,
    INotificationKinds kinds,
    NotificationPreferenceReader preferences,
    TimeProvider timeProvider,
    IOptions<ServiceIdentityOptions> services) : INotifier
{
    // Os avisos retirados nesta unidade de trabalho, ainda não gravados: o banco ainda os devolve como não lidos, e um
    // aviso novo sobre o mesmo alvo (o "saiu de você" logo depois de retirar o "chegou para você") não pode somar neles.
    private readonly HashSet<Guid> _removed = [];

    public async Task<IReadOnlyList<Notification>> NotifyAsync(NotificationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var kind = kinds.Find(request.Kind)
            ?? throw new InvalidOperationException($"Tipo de aviso não registrado: '{request.Kind}'.");

        // Quem fez nunca é avisado; quem saiu da empresa ou teve a conta desativada também não, nem uma identidade
        // que não é pessoa (o cérebro): ninguém lê o sino dela, e o e-mail iria para um endereço que não existe.
        var candidates = request.Recipients.Where(recipient => recipient != request.ActorId).Distinct().ToList();
        if (candidates.Count == 0)
        {
            return [];
        }

        var serviceSubjects = services.Value.Subjects.ToList();
        var people = identity.Users.Where(user => user.IsActive
            && !user.ExternalIdentities.Any(external => serviceSubjects.Contains(external.Subject)));
        var members = await identity.Memberships
            .Where(membership => candidates.Contains(membership.UserId))
            .Join(people, membership => membership.UserId, user => user.Id, (membership, _) => membership.UserId)
            .ToListAsync(cancellationToken);
        if (members.Count == 0)
        {
            return [];
        }

        var open = (await db.Notifications
            .Where(notification => notification.Target == request.Target && notification.ReadAt == null && members.Contains(notification.RecipientId))
            .ToListAsync(cancellationToken))
            .Where(notification => !_removed.Contains(notification.Id))
            .GroupBy(notification => notification.RecipientId)
            .ToDictionary(group => group.Key, group => group.MaxBy(notification => notification.LastOccurredAt)!);
        var wantsEmail = await preferences.WhoWantsAsync(members, kind, NotificationChannels.Email, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var touched = new List<Notification>(members.Count);
        foreach (var recipient in members)
        {
            TimeSpan? emailAfter = wantsEmail.Contains(recipient) ? kind.EmailWait : null;
            if (open.TryGetValue(recipient, out var existing))
            {
                var outranks = kinds.Find(existing.Kind) is not { } current || kind.Priority > current.Priority;
                existing.Recur(kind.Name, request.Anchor, request.ActorId, outranks, now, emailAfter);
                touched.Add(existing);
            }
            else
            {
                var notification = Notification.Create(recipient, kind.Name, request.Target, request.Anchor, request.ActorId, now, emailAfter);
                db.Notifications.Add(notification);
                touched.Add(notification);
            }
        }

        return touched;
    }

    public async Task MarkTargetReadAsync(Guid recipientId, string target, CancellationToken cancellationToken)
    {
        var unread = await db.Notifications
            .Where(notification => notification.RecipientId == recipientId && notification.Target == target && notification.ReadAt == null)
            .ToListAsync(cancellationToken);
        Notification.MarkAllRead(unread, timeProvider.GetUtcNow());
    }

    public async Task WithdrawAsync(
        string target,
        IReadOnlyCollection<Guid>? recipients,
        IReadOnlyCollection<string>? kindNames,
        CancellationToken cancellationToken)
    {
        var query = db.Notifications.Where(notification => notification.Target == target && notification.ReadAt == null);
        if (recipients is not null)
        {
            query = query.Where(notification => recipients.Contains(notification.RecipientId));
        }

        if (kindNames is not null)
        {
            query = query.Where(notification => kindNames.Contains(notification.Kind));
        }

        var withdrawn = await query.ToListAsync(cancellationToken);
        db.Notifications.RemoveRange(withdrawn);
        _removed.UnionWith(withdrawn.Select(notification => notification.Id));
        foreach (var group in withdrawn.GroupBy(notification => notification.RecipientId))
        {
            // A contagem do sino de quem perdeu o aviso muda; o evento vai pelo primeiro aviso que saiu, com todos.
            group.First().Withdrawn([.. group.Select(notification => notification.Id)]);
        }
    }

    public async Task RemoveForTargetAsync(string target, CancellationToken cancellationToken)
    {
        var removed = await db.Notifications.Where(notification => notification.Target == target).ToListAsync(cancellationToken);
        db.Notifications.RemoveRange(removed);
        _removed.UnionWith(removed.Select(notification => notification.Id));
        foreach (var group in removed.GroupBy(notification => notification.RecipientId))
        {
            group.First().Withdrawn([.. group.Select(notification => notification.Id)]);
        }
    }
}

/// <summary>O que cada pessoa quer receber por um canal de fora, com o padrão do tipo quando ela não escolheu.</summary>
internal sealed class NotificationPreferenceReader(INotificationsDbContext db)
{
    public async Task<HashSet<Guid>> WhoWantsAsync(
        IReadOnlyCollection<Guid> people,
        NotificationKind kind,
        string channel,
        CancellationToken cancellationToken)
    {
        var chosen = await db.NotificationPreferences
            .Where(preference => people.Contains(preference.UserId) && preference.Topic == kind.Topic && preference.Channel == channel)
            .ToDictionaryAsync(preference => preference.UserId, preference => preference.Enabled, cancellationToken);

        return [.. people.Where(person => chosen.TryGetValue(person, out var enabled) ? enabled : kind.DefaultsTo(channel))];
    }

    public async Task<bool> WantsAsync(Guid person, NotificationKind kind, string channel, CancellationToken cancellationToken) =>
        (await WhoWantsAsync([person], kind, channel, cancellationToken)).Contains(person);
}
