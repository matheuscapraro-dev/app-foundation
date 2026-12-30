using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Domain;
using Foundation.Identity;

namespace Foundation.Notifications;

/// <summary>Um aviso como a pessoa vê: já escrito pelo app, com o tópico e quem causou.</summary>
public sealed record NotificationResponse(
    Guid Id,
    string Kind,
    string Topic,
    string Target,
    string? Anchor,
    string Title,
    string? Body,
    string Path,
    NotificationActorResponse? Actor,
    int Count,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastOccurredAt,
    DateTimeOffset? SeenAt,
    DateTimeOffset? ReadAt,
    DateTimeOffset? ArchivedAt);

public sealed record NotificationActorResponse(Guid Id, string Name);

/// <summary>Uma página de avisos; <see cref="NextCursor"/> nulo é o fim.</summary>
public sealed record NotificationPageResponse(IReadOnlyList<NotificationResponse> Items, string? NextCursor);

/// <summary>Quantos avisos não lidos a pessoa tem, no total, ainda não vistos e por tópico.</summary>
public sealed record NotificationSummaryResponse(int Unread, int Unseen, IReadOnlyDictionary<string, int> UnreadByTopic);

/// <param name="Unread">Só os não lidos.</param>
/// <param name="Archived">Só os arquivados; sem isto, só os que não estão arquivados.</param>
public sealed record NotificationListQuery(
    bool Unread = false,
    bool Archived = false,
    string? Topic = null,
    string? Target = null,
    string? Cursor = null,
    int Limit = NotificationCenter.DefaultLimit);

/// <summary>
/// A central de avisos de quem está logado, na empresa da sessão: listar, contar, ler, arquivar e
/// marcar como vistos. Só os avisos da própria pessoa.
/// </summary>
public sealed class NotificationCenter(
    INotificationsDbContext db,
    INotificationKinds kinds,
    NotificationResponder responder,
    IUserContext currentUser,
    TimeProvider timeProvider)
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;

    private static readonly Error InvalidQuery = Error.Validation(new Dictionary<string, string[]>
    {
        ["query"] = ["Filtro de avisos inválido."],
    });

    public async Task<Result<NotificationPageResponse>> ListAsync(NotificationListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Limit is < 1 or > MaxLimit || (query.Cursor is { } raw && !TryParseCursor(raw, out _)))
        {
            return InvalidQuery;
        }

        var notifications = Mine().AsNoTracking();
        notifications = query.Archived
            ? notifications.Where(notification => notification.ArchivedAt != null)
            : notifications.Where(notification => notification.ArchivedAt == null);
        if (query.Unread)
        {
            notifications = notifications.Where(notification => notification.ReadAt == null);
        }

        if (query.Topic is { } topic)
        {
            var names = KindsOf(topic);
            notifications = notifications.Where(notification => names.Contains(notification.Kind));
        }

        if (query.Target is { } target)
        {
            notifications = notifications.Where(notification => notification.Target == target);
        }

        if (query.Cursor is { } cursor && TryParseCursor(cursor, out var after))
        {
            notifications = notifications.Where(notification =>
                notification.LastOccurredAt < after.At
                || (notification.LastOccurredAt == after.At && notification.Id.CompareTo(after.Id) < 0));
        }

        var page = await notifications
            .OrderByDescending(notification => notification.LastOccurredAt)
            .ThenByDescending(notification => notification.Id)
            .Take(query.Limit + 1)
            .ToListAsync(cancellationToken);

        var hasMore = page.Count > query.Limit;
        if (hasMore)
        {
            page.RemoveAt(page.Count - 1);
        }

        var items = await responder.RespondAsync(page, cancellationToken);
        return new NotificationPageResponse(items, hasMore ? FormatCursor(page[^1].LastOccurredAt, page[^1].Id) : null);
    }

    public async Task<NotificationSummaryResponse> SummaryAsync(CancellationToken cancellationToken)
    {
        var unread = await Mine()
            .Where(notification => notification.ReadAt == null && notification.ArchivedAt == null)
            .GroupBy(notification => new { notification.Kind, Unseen = notification.SeenAt == null })
            .Select(group => new { group.Key.Kind, group.Key.Unseen, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var byTopic = unread
            .GroupBy(row => kinds.Find(row.Kind)?.Topic ?? row.Kind)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Count), StringComparer.Ordinal);
        return new NotificationSummaryResponse(unread.Sum(row => row.Count), unread.Where(row => row.Unseen).Sum(row => row.Count), byTopic);
    }

    public Task<Result> MarkReadAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, notification => notification.MarkRead(timeProvider.GetUtcNow()), cancellationToken);

    public Task<Result> MarkUnreadAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, notification => notification.MarkUnread(), cancellationToken);

    public Task<Result> ArchiveAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, notification => notification.Archive(timeProvider.GetUtcNow()), cancellationToken);

    public Task<Result> RestoreAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, notification => notification.Restore(), cancellationToken);

    /// <summary>Lê todos os não lidos, de um tópico ou de um alvo (a tela do alvo aberta) quando informado.</summary>
    public async Task MarkAllReadAsync(string? topic, string? target, CancellationToken cancellationToken)
    {
        var unread = Mine().Where(notification => notification.ReadAt == null);
        if (topic is not null)
        {
            var names = KindsOf(topic);
            unread = unread.Where(notification => names.Contains(notification.Kind));
        }

        if (target is not null)
        {
            unread = unread.Where(notification => notification.Target == target);
        }

        Notification.MarkAllRead(await unread.ToListAsync(cancellationToken), timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>A pessoa abriu a lista e viu estes avisos (os ids que estavam na tela).</summary>
    public async Task MarkSeenAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var unseen = await Mine()
            .Where(notification => ids.Contains(notification.Id) && notification.SeenAt == null)
            .ToListAsync(cancellationToken);
        Notification.MarkAllSeen(unseen, timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<Result> ChangeAsync(Guid id, Action<Notification> change, CancellationToken cancellationToken)
    {
        var notification = await Mine().FirstOrDefaultAsync(notification => notification.Id == id, cancellationToken);
        if (notification is null)
        {
            return NotificationErrors.NotFound;
        }

        change(notification);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>Os avisos da pessoa logada, na empresa da sessão (o filtro de empresa vem do contexto).</summary>
    private IQueryable<Notification> Mine()
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("A central de avisos exige quem está logado.");
        return db.Notifications.Where(notification => notification.RecipientId == userId);
    }

    private List<string> KindsOf(string topic) =>
        [.. kinds.All.Where(kind => kind.Topic == topic).Select(kind => kind.Name)];

    internal static string FormatCursor(DateTimeOffset at, Guid id) =>
        string.Create(CultureInfo.InvariantCulture, $"{at.UtcTicks}_{id:N}");

    internal static bool TryParseCursor(string cursor, out (DateTimeOffset At, Guid Id) after)
    {
        after = default;
        var parts = cursor.Split('_');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks
            || !Guid.TryParseExact(parts[1], "N", out var id))
        {
            return false;
        }

        after = (new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }
}
