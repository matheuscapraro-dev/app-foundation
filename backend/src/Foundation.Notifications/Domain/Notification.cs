using Foundation.Domain;

namespace Foundation.Notifications;

/// <summary>
/// Um aviso para uma pessoa da equipe: o que aconteceu (<see cref="Kind"/>, registrado pelo app) e onde
/// (<see cref="Target"/>, a referência <c>app/tipo/id</c>, e <see cref="Anchor"/>, o ponto dentro dele). É da
/// pessoa: só ela vê e marca. Enquanto não lido, novos motivos sobre o mesmo alvo entram no mesmo aviso
/// (<see cref="Recur"/>): a contagem sobe e o tipo passa a ser o mais forte. Quem fez a ação nunca é avisado.
/// </summary>
[NotAudited]
public sealed class Notification : AggregateRoot, ITenantOwned
{
    public const int MaxKindLength = 100;
    public const int MaxTargetLength = 200;
    public const int MaxAnchorLength = 200;

    private Notification()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid RecipientId { get; private set; }

    /// <summary>O nome do tipo, registrado pelo app (<c>task.assigned</c>). Do motivo mais forte, quando somam.</summary>
    public string Kind { get; private set; } = null!;

    /// <summary>A referência do que o aviso aponta: <c>&lt;app&gt;/&lt;tipo&gt;/&lt;id&gt;</c>.</summary>
    public string Target { get; private set; } = null!;

    /// <summary>Um ponto dentro do alvo (o comentário, a nota), para o link abrir nele. O da ocorrência mais recente.</summary>
    public string? Anchor { get; private set; }

    /// <summary>Quem causou o motivo mais forte; nulo quando foi o sistema.</summary>
    public Guid? ActorId { get; private set; }

    /// <summary>Quantas vezes algo aconteceu no alvo desde que o aviso nasceu sem ser lido ("3 comentários novos").</summary>
    public int Count { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>A ocorrência mais recente: é por ela que a lista ordena.</summary>
    public DateTimeOffset LastOccurredAt { get; private set; }

    /// <summary>A pessoa viu o aviso na lista, mesmo sem abrir. Ler conta como ver.</summary>
    public DateTimeOffset? SeenAt { get; private set; }

    public DateTimeOffset? ReadAt { get; private set; }

    /// <summary>A primeira leitura; fica mesmo se a pessoa marcar de novo como não lido (é o lembrete dela).</summary>
    public DateTimeOffset? FirstReadAt { get; private set; }

    /// <summary>A pessoa tirou o aviso da lista. Arquivar lê.</summary>
    public DateTimeOffset? ArchivedAt { get; private set; }

    /// <summary>Quando o aviso vira e-mail se continuar sem ler. Nulo: nenhum e-mail por vir.</summary>
    public DateTimeOffset? EmailDueAt { get; private set; }

    public DateTimeOffset? EmailedAt { get; private set; }

    public bool IsRead => ReadAt is not null;

    /// <param name="emailAfter">Quanto esperar a pessoa ler antes do e-mail; nulo, sem e-mail.</param>
    public static Notification Create(
        Guid recipientId,
        string kind,
        string target,
        string? anchor,
        Guid? actorId,
        DateTimeOffset now,
        TimeSpan? emailAfter)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        if (actorId == recipientId)
        {
            throw new ArgumentException("Quem fez a ação não é avisado dela.", nameof(actorId));
        }

        if (kind.Length > MaxKindLength || target.Length > MaxTargetLength || anchor?.Length > MaxAnchorLength)
        {
            throw new ArgumentException("Tipo, alvo ou âncora longos demais para um aviso.", nameof(target));
        }

        var notification = new Notification
        {
            RecipientId = recipientId,
            Kind = kind,
            Target = target,
            Anchor = anchor,
            ActorId = actorId,
            Count = 1,
            CreatedAt = now,
            LastOccurredAt = now,
            EmailDueAt = now + emailAfter,
        };

        notification.Raise(new NotificationCreated(notification.Id, recipientId));
        return notification;
    }

    /// <summary>
    /// Mais um motivo sobre o mesmo alvo, com o aviso ainda não lido: soma no mesmo aviso. O tipo passa a
    /// ser o mais forte (<paramref name="outranks"/>); a pessoa volta a ter algo novo para ver; o e-mail que
    /// ainda não saiu continua, e passa a existir se o motivo novo pede e-mail.
    /// </summary>
    /// <param name="outranks">O tipo novo é mais forte que o atual.</param>
    public void Recur(string kind, string? anchor, Guid? actorId, bool outranks, DateTimeOffset now, TimeSpan? emailAfter)
    {
        if (IsRead)
        {
            throw new InvalidOperationException("Aviso lido não recebe motivo novo: nasce outro.");
        }

        Count += 1;
        LastOccurredAt = now;
        SeenAt = null;
        if (anchor is not null)
        {
            Anchor = anchor;
        }

        if (outranks)
        {
            Kind = kind;
            ActorId = actorId;
        }

        if (emailAfter is { } wait && EmailDueAt is null && EmailedAt is null)
        {
            EmailDueAt = now + wait;
        }

        Raise(new NotificationRecurred(Id, RecipientId));
    }

    /// <summary>Marca como lido e cancela o e-mail que ainda não saiu; ler de novo não muda nada.</summary>
    public void MarkRead(DateTimeOffset now)
    {
        if (ReadAt is not null)
        {
            return;
        }

        ApplyRead(now);
        Raise(new NotificationsRead(RecipientId, [Id]));
    }

    /// <summary>Volta a não lido (o lembrete da pessoa). Não traz o e-mail de volta.</summary>
    public void MarkUnread()
    {
        if (ReadAt is null)
        {
            return;
        }

        ReadAt = null;
        ArchivedAt = null;
        Raise(new NotificationsRead(RecipientId, [Id]));
    }

    /// <summary>Arquiva (tira da lista principal); arquivar lê.</summary>
    public void Archive(DateTimeOffset now)
    {
        if (ArchivedAt is not null)
        {
            return;
        }

        if (ReadAt is null)
        {
            ApplyRead(now);
        }

        ArchivedAt = now;
        Raise(new NotificationsRead(RecipientId, [Id]));
    }

    /// <summary>Volta para a lista principal, lido como estava.</summary>
    public void Restore()
    {
        if (ArchivedAt is null)
        {
            return;
        }

        ArchivedAt = null;
        Raise(new NotificationsRead(RecipientId, [Id]));
    }

    /// <summary>O e-mail saiu: não sai de novo.</summary>
    public void MarkEmailed(DateTimeOffset now)
    {
        EmailedAt = now;
        EmailDueAt = null;
        Raise(new NotificationDelivered(Id, RecipientId));
    }

    /// <summary>O e-mail não vai sair (a pessoa desligou, ou não está mais na empresa).</summary>
    public void SkipEmail() => EmailDueAt = null;

    /// <summary>Lê de uma vez avisos de uma pessoa, com um anúncio só: para as telas, "os avisos dela mudaram".</summary>
    public static void MarkAllRead(IReadOnlyList<Notification> notifications, DateTimeOffset now)
    {
        var changed = notifications.Where(notification => notification.ReadAt is null).ToList();
        foreach (var notification in changed)
        {
            notification.ApplyRead(now);
        }

        if (changed.Count > 0)
        {
            changed[0].Raise(new NotificationsRead(changed[0].RecipientId, [.. changed.Select(notification => notification.Id)]));
        }
    }

    /// <summary>A pessoa abriu a lista e viu estes avisos, sem abri-los.</summary>
    public static void MarkAllSeen(IReadOnlyList<Notification> notifications, DateTimeOffset now)
    {
        var changed = notifications.Where(notification => notification.SeenAt is null).ToList();
        foreach (var notification in changed)
        {
            notification.SeenAt = now;
        }

        if (changed.Count > 0)
        {
            changed[0].Raise(new NotificationsSeen(changed[0].RecipientId, [.. changed.Select(notification => notification.Id)]));
        }
    }

    /// <summary>
    /// Avisos desta pessoa foram retirados (o motivo deixou de valer): a contagem dela muda. Um anúncio só, por
    /// este aviso, com os ids de todos os que saíram (quem acompanha cada aviso sabe quais sumiram).
    /// </summary>
    internal void Withdrawn(IReadOnlyList<Guid> removedIds) => Raise(new NotificationsRead(RecipientId, removedIds));

    private void ApplyRead(DateTimeOffset now)
    {
        ReadAt = now;
        FirstReadAt ??= now;
        SeenAt ??= now;
        EmailDueAt = null;
    }
}

/// <summary>Nasceu um aviso para uma pessoa.</summary>
[DomainEvent("notification.created")]
public sealed record NotificationCreated(Guid NotificationId, Guid RecipientId) : IDomainEvent;

/// <summary>Um aviso ainda não lido recebeu mais um motivo.</summary>
[DomainEvent("notification.recurred")]
public sealed record NotificationRecurred(Guid NotificationId, Guid RecipientId) : IDomainEvent;

/// <summary>Avisos de uma pessoa foram lidos, arquivados ou voltaram: a contagem dela mudou.</summary>
[DomainEvent("notification.read")]
public sealed record NotificationsRead(Guid RecipientId, IReadOnlyList<Guid> NotificationIds) : IDomainEvent;

/// <summary>A pessoa viu avisos na lista (sem abrir).</summary>
[DomainEvent("notification.seen")]
public sealed record NotificationsSeen(Guid RecipientId, IReadOnlyList<Guid> NotificationIds) : IDomainEvent;

/// <summary>Um aviso saiu por um canal de fora (e-mail).</summary>
[DomainEvent("notification.delivered")]
public sealed record NotificationDelivered(Guid NotificationId, Guid RecipientId) : IDomainEvent;

public static class NotificationErrors
{
    public static readonly Error NotFound = Error.NotFound("notifications.not_found", "Aviso não encontrado.");
}
