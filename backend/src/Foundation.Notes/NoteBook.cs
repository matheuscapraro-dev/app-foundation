using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Domain;
using Foundation.Files;
using Foundation.Identity;

namespace Foundation.Notes;

/// <summary>
/// As notas como a tela as lê: as de um alvo (fixadas primeiro, depois da mais nova para a mais antiga),
/// com o nome de quem escreveu e de quem foi marcado, os arquivos, o recibo das menções para quem
/// escreveu e o aviso não lido de quem vê. A permissão de cada alvo é do app (<see cref="INoteTargets"/>).
/// </summary>
public sealed class NoteBook(
    INotesDbContext db,
    INoteTargets targets,
    ICurrentActor actor,
    IOptions<NotesOptions> options)
{
    /// <summary>Teto de notas devolvidas por alvo: mais que isso a tela não lê de uma vez.</summary>
    public const int MaxNotes = 500;

    public async Task<Result<NotesResponse>> ListAsync(string target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        var access = await targets.AccessAsync(target, cancellationToken);
        if (access == NoteAccess.None)
        {
            return NoteErrors.TargetNotFound;
        }

        var notes = await db.Notes.AsNoTracking()
            .Where(note => note.Target == target)
            .OrderByDescending(note => note.Pinned)
            .ThenByDescending(note => note.CreatedAt)
            .Take(MaxNotes)
            .ToListAsync(cancellationToken);
        return new NotesResponse(await RespondAsync(notes, cancellationToken), access == NoteAccess.Write);
    }

    /// <summary>Uma nota, depois de escrita ou corrigida (quem chama já conferiu o acesso).</summary>
    public async Task<Result<NoteResponse>> GetAsync(Guid noteId, CancellationToken cancellationToken)
    {
        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == noteId, cancellationToken);
        return note is null ? NoteErrors.NotFound : (await RespondAsync([note], cancellationToken))[0];
    }

    /// <summary>Quem pode ser marcado: os membros ativos da empresa, por nome.</summary>
    public async Task<IReadOnlyList<MentionablePersonResponse>> MentionableAsync(CancellationToken cancellationToken) =>
        await db.Memberships
            .Join(db.Users.Where(user => user.IsActive), membership => membership.UserId, user => user.Id, (_, user) => user)
            .OrderBy(user => user.Name)
            .Select(user => new MentionablePersonResponse(user.Id, user.Name, user.Email))
            .ToListAsync(cancellationToken);

    private async Task<List<NoteResponse>> RespondAsync(List<Note> notes, CancellationToken cancellationToken)
    {
        if (notes.Count == 0)
        {
            return [];
        }

        var viewerId = actor.UserId;
        var noteIds = notes.Select(note => note.Id).ToList();
        var files = (await db.NoteAttachments.AsNoTracking()
            .Where(attachment => noteIds.Contains(attachment.NoteId))
            .Join(db.StoredFiles, attachment => attachment.FileId, file => file.Id, (attachment, file) => new
            {
                attachment.NoteId,
                attachment.Position,
                File = new NoteFileResponse(file.Id, file.FileName, file.ContentType, file.Size, false),
            })
            .ToListAsync(cancellationToken))
            .GroupBy(row => row.NoteId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(row => row.Position)
                    .Select(row => row.File with { Inline = FileUploads.CanShowInline(row.File.ContentType) })
                    .ToList());

        var people = notes.SelectMany(note => note.MentionedUserIds)
            .Concat(notes.Where(note => note.AuthorId is not null).Select(note => note.AuthorId!.Value))
            .Distinct()
            .ToList();
        var names = await db.Users.Where(user => people.Contains(user.Id)).ToDictionaryAsync(user => user.Id, user => user.Name, cancellationToken);
        var receipts = await MentionReceiptBook.ReadAsync(db, options.Value, notes, viewerId, cancellationToken);

        return
        [
            .. notes.Select(note => new NoteResponse(
                note.Id,
                note.Target,
                note.Body,
                note.Pinned,
                note.AuthorId is { } authorId ? new NotePersonResponse(authorId, names.GetValueOrDefault(authorId, Mentions.RemovedPerson)) : null,
                note.CreatedAt,
                note.EditedAt,
                [.. note.MentionedUserIds.Select(userId => new NotePersonResponse(userId, names.GetValueOrDefault(userId, Mentions.RemovedPerson)))],
                files.GetValueOrDefault(note.Id) ?? [],
                note.IsAuthor(viewerId) ? receipts.ReceiptsOf(note) : null,
                receipts.IsUnreadByViewer(note.Id),
                note.IsAuthor(viewerId))),
        ];
    }
}

/// <summary>
/// O que aconteceu com os avisos de menção de um punhado de notas: para quem escreveu, o estado de cada
/// pessoa marcada; para quem foi marcado, se ainda não leu. Lido dos avisos da plataforma, numa consulta.
/// </summary>
internal sealed class MentionReceiptBook
{
    private readonly Dictionary<(Guid NoteId, Guid UserId), MentionNotice> _notices;
    private readonly HashSet<Guid> _members;
    private readonly Guid? _viewerId;

    private MentionReceiptBook(Dictionary<(Guid, Guid), MentionNotice> notices, HashSet<Guid> members, Guid? viewerId)
    {
        _notices = notices;
        _members = members;
        _viewerId = viewerId;
    }

    public static async Task<MentionReceiptBook> ReadAsync(
        INotesDbContext db,
        NotesOptions options,
        IReadOnlyList<Note> notes,
        Guid? viewerId,
        CancellationToken cancellationToken)
    {
        var authored = notes.Where(note => note.IsAuthor(viewerId)).ToList();
        var mentioningViewer = notes.Where(note => viewerId is { } id && note.MentionedUserIds.Contains(id)).ToList();
        if (authored.Count == 0 && mentioningViewer.Count == 0)
        {
            return new MentionReceiptBook([], [], viewerId);
        }

        var targets = authored.Concat(mentioningViewer).Select(note => note.Id).Distinct().ToDictionary(options.NoteTarget);
        var targetList = targets.Keys.ToList();
        var mineTargets = authored.Select(note => options.NoteTarget(note.Id)).ToList();
        var notices = (await db.Notifications.AsNoTracking()
            .Where(notification => notification.Kind == NoteNames.MentionKind
                && targetList.Contains(notification.Target)
                && (mineTargets.Contains(notification.Target) || notification.RecipientId == viewerId))
            .Select(notification => new
            {
                notification.Target,
                notification.RecipientId,
                notification.CreatedAt,
                notification.SeenAt,
                notification.FirstReadAt,
                notification.EmailedAt,
            })
            .ToListAsync(cancellationToken))
            .Select(row => new MentionNotice(
                targets[row.Target],
                row.RecipientId,
                row.CreatedAt,
                row.SeenAt,
                row.FirstReadAt,
                row.EmailedAt))
            .ToList();

        // Quem foi marcado e ainda não tem aviso está a caminho, se ainda é da equipe. Quem saiu da equipe
        // sem ler não será mais avisado (o que já tinha lido continua lido).
        var mentioned = authored.SelectMany(note => note.MentionedUserIds).Distinct().ToList();
        var members = mentioned.Count == 0
            ? []
            : (await db.Memberships.AsNoTracking()
                .Where(membership => mentioned.Contains(membership.UserId))
                .Join(db.Users.Where(user => user.IsActive), membership => membership.UserId, user => user.Id, (membership, _) => membership.UserId)
                .ToListAsync(cancellationToken))
                .ToHashSet();

        // Um aviso por alvo e pessoa enquanto não lido; depois de lido, uma nova menção abre outro: vale o mais novo.
        var latest = new Dictionary<(Guid, Guid), MentionNotice>();
        foreach (var notice in notices.OrderBy(notice => notice.CreatedAt))
        {
            latest[(notice.NoteId, notice.RecipientId)] = notice;
        }

        return new MentionReceiptBook(latest, members, viewerId);
    }

    /// <summary>O estado do aviso de cada pessoa marcada, na ordem do texto.</summary>
    public IReadOnlyList<MentionReceiptResponse> ReceiptsOf(Note note) =>
        [.. note.MentionedUserIds.Select(userId => ReceiptOf(note.Id, userId))];

    /// <summary>Quem vê foi marcado na nota e ainda não leu o aviso.</summary>
    public bool IsUnreadByViewer(Guid noteId) =>
        _viewerId is { } viewerId && _notices.TryGetValue((noteId, viewerId), out var own) && own.ReadAt is null;

    private MentionReceiptResponse ReceiptOf(Guid noteId, Guid userId)
    {
        var notice = _notices.GetValueOrDefault((noteId, userId));
        if (notice is { ReadAt: not null } || (notice is not null && _members.Contains(userId)))
        {
            return notice.ToReceipt();
        }

        var status = _members.Contains(userId) ? MentionReceiptStatus.Pending : MentionReceiptStatus.NotNotified;
        return new MentionReceiptResponse(userId, status, notice?.CreatedAt, notice?.SeenAt, null, notice?.EmailedAt);
    }

    private sealed record MentionNotice(
        Guid NoteId,
        Guid RecipientId,
        DateTimeOffset CreatedAt,
        DateTimeOffset? SeenAt,
        DateTimeOffset? ReadAt,
        DateTimeOffset? EmailedAt)
    {
        public MentionReceiptResponse ToReceipt() => new(
            RecipientId,
            ReadAt is not null ? MentionReceiptStatus.Read
                : SeenAt is not null ? MentionReceiptStatus.Seen
                : MentionReceiptStatus.Notified,
            CreatedAt,
            SeenAt ?? ReadAt,
            ReadAt,
            EmailedAt);
    }
}
