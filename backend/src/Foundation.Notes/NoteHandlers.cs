using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Notifications;
using Foundation.Realtime;

namespace Foundation.Notes;

/// <summary>Os eventos do stream das telas que as notas publicam. O front do app inclui no contrato dele.</summary>
public static class NoteRealtimeEvents
{
    /// <summary>As notas de um alvo mudaram (nova, corrigida, fixada, apagada). Para toda a empresa: só o alvo vai junto.</summary>
    public const string Changed = "notes.changed";
}

public sealed record NotesChangedRealtimePayload(string Target);

/// <summary>Leva a mudança às telas abertas no alvo, que releem a lista.</summary>
internal sealed class NoteRealtimeNotifier(IRealtimePublisher publisher)
    : IDomainEventHandler<NoteChanged>, IDomainEventHandler<NoteDeleted>
{
    public Task Handle(NoteChanged domainEvent, CancellationToken cancellationToken) =>
        publisher.PublishAsync(NoteRealtimeEvents.Changed, new NotesChangedRealtimePayload(domainEvent.Target), null, cancellationToken);

    public Task Handle(NoteDeleted domainEvent, CancellationToken cancellationToken) =>
        publisher.PublishAsync(NoteRealtimeEvents.Changed, new NotesChangedRealtimePayload(domainEvent.Target), null, cancellationToken);
}

/// <summary>
/// Quem é marcado é avisado (uma vez por nota: corrigir a nota não avisa de novo quem já foi avisado), e
/// quem deixa de ser marcado antes de ler perde o aviso.
/// </summary>
internal sealed class NoteMentionNotifier(INotesDbContext db, INotifier notifier, IOptions<NotesOptions> options)
    : IDomainEventHandler<NoteMentioned>, IDomainEventHandler<NoteUnmentioned>
{
    public async Task Handle(NoteMentioned domainEvent, CancellationToken cancellationToken)
    {
        // A nota pode ter sido apagada antes de o evento chegar: aí não há para onde levar.
        if (!await db.Notes.AnyAsync(note => note.Id == domainEvent.NoteId, cancellationToken))
        {
            return;
        }

        var target = options.Value.NoteTarget(domainEvent.NoteId);
        var alreadyNotified = await db.Notifications
            .Where(notification => notification.Target == target && notification.Kind == NoteNames.MentionKind)
            .Select(notification => notification.RecipientId)
            .ToListAsync(cancellationToken);
        var recipients = domainEvent.UserIds.Except(alreadyNotified).ToList();
        if (recipients.Count == 0)
        {
            return;
        }

        await notifier.NotifyAsync(new NotificationRequest(NoteNames.MentionKind, target, recipients, domainEvent.AuthorId), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task Handle(NoteUnmentioned domainEvent, CancellationToken cancellationToken)
    {
        await notifier.WithdrawAsync(options.Value.NoteTarget(domainEvent.NoteId), [.. domainEvent.UserIds], [NoteNames.MentionKind], cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// Escreve o aviso de menção: "Ana mencionou você em &lt;alvo&gt;", com o começo da nota em texto puro e o
/// link para o alvo aberto na nota. O nome e o caminho do alvo são do app (<see cref="INoteTargets"/>).
/// </summary>
internal sealed class NoteMentionRenderer(INotesDbContext db, INoteTargets targets, IOptions<NotesOptions> options) : INotificationRenderer
{
    /// <summary>Quanto do texto vai no aviso.</summary>
    private const int ExcerptLength = 200;

    public async Task<IReadOnlyDictionary<Guid, RenderedNotification>> RenderAsync(
        IReadOnlyList<NotificationToRender> notifications,
        CancellationToken cancellationToken)
    {
        var mentions = notifications
            .Where(notification => notification.Kind == NoteNames.MentionKind)
            .Select(notification => (Notification: notification, NoteId: options.Value.NoteIdOf(notification.Target)))
            .Where(pair => pair.NoteId is not null)
            .ToList();
        if (mentions.Count == 0)
        {
            return new Dictionary<Guid, RenderedNotification>();
        }

        var noteIds = mentions.Select(pair => pair.NoteId!.Value).Distinct().ToList();
        var notes = await db.Notes.AsNoTracking()
            .Where(note => noteIds.Contains(note.Id))
            .Select(note => new { note.Id, note.Target, note.Body })
            .ToDictionaryAsync(note => note.Id, cancellationToken);
        var described = await targets.DescribeAsync([.. notes.Values.Select(note => note.Target).Distinct()], cancellationToken);

        var mentioned = notes.Values.SelectMany(note => Mentions.In(note.Body)).Distinct().ToList();
        var names = mentioned.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Users.Where(user => mentioned.Contains(user.Id)).ToDictionaryAsync(user => user.Id, user => user.Name, cancellationToken);

        var rendered = new Dictionary<Guid, RenderedNotification>();
        foreach (var (notification, noteId) in mentions)
        {
            if (!notes.TryGetValue(noteId!.Value, out var note) || !described.TryGetValue(note.Target, out var where))
            {
                continue;
            }

            var who = notification.ActorName ?? "Alguém";
            var times = notification.Count > 1 ? $" ({notification.Count} vezes)" : string.Empty;
            var separator = where.Path.Contains('?', StringComparison.Ordinal) ? '&' : '?';
            rendered[notification.Id] = new RenderedNotification(
                $"{who} mencionou você em {where.Title}{times}",
                Excerpt(Mentions.ToPlainText(note.Body, names)),
                $"{where.Path}{separator}note={note.Id:D}");
        }

        return rendered;
    }

    private static string? Excerpt(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length == 0 ? null : line.Length <= ExcerptLength ? line : string.Concat(line.AsSpan(0, ExcerptLength - 1).TrimEnd(), "…");
    }
}
