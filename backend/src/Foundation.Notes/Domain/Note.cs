using Foundation.Domain;

namespace Foundation.Notes;

/// <summary>
/// Uma anotação livre da equipe sobre um registro do app (<see cref="Target"/>, a referência
/// <c>app/tipo/id</c>): o que se combinou na ligação, o que o cliente pediu. Só quem escreveu edita ou
/// apaga; qualquer pessoa que lê o alvo pode fixá-la no topo. Quem é marcado no texto
/// (<see cref="Mentions"/>) fica em <see cref="MentionedUserIds"/>, e cada pessoa marcada de novo é
/// anunciada uma vez (<see cref="NoteMentioned"/>), para ser avisada. Apagar é exclusão lógica: a nota some das
/// listas com os arquivos dela, e dá para restaurar.
/// </summary>
public sealed class Note : AggregateRoot, ITenantOwned, IAuditable, ISoftDeletable
{
    public const int MaxBodyLength = 10_000;
    public const int MaxTargetLength = 200;

    /// <summary>Quantos arquivos uma nota leva: alguns prints e documentos, não uma pasta.</summary>
    public const int MaxAttachments = 10;

    private Note()
    {
    }

    public Guid TenantId { get; private set; }

    /// <summary>A referência do registro da nota: <c>&lt;app&gt;/&lt;tipo&gt;/&lt;id&gt;</c>.</summary>
    public string Target { get; private set; } = null!;

    public string Body { get; private set; } = null!;

    public bool Pinned { get; private set; }

    /// <summary>Quem o texto marca, sem quem escreveu (ninguém se avisa sozinho).</summary>
    public IReadOnlyList<Guid> MentionedUserIds { get; private set; } = [];

    /// <summary>Quem escreveu. Nulo quando a conta de quem escreveu foi apagada.</summary>
    public Guid? AuthorId { get; private set; }

    /// <summary>Quando o texto mudou pela última vez; nulo se nunca foi editado.</summary>
    public DateTimeOffset? EditedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public Guid? DeletedBy { get; private set; }

    /// <param name="withAttachments">A nota leva arquivos: aí o texto pode ficar em branco (um print basta).</param>
    public static Note Create(string target, string body, Guid? authorId, bool withAttachments = false)
    {
        var note = new Note { Target = ValidTarget(target), Body = ValidBody(body, withAttachments), AuthorId = authorId };
        note.Raise(new NoteChanged(note.Id, note.Target));
        note.Raise(new NoteCreated(note.Id, note.Target, authorId));
        note.UpdateMentions();
        return note;
    }

    /// <param name="hasAttachments">A nota tem arquivos: aí o texto pode ficar em branco.</param>
    public Result Edit(string body, Guid? editorId, DateTimeOffset now, bool hasAttachments = false)
    {
        if (!IsAuthor(editorId))
        {
            return NoteErrors.NotAuthor;
        }

        var newBody = ValidBody(body, hasAttachments);
        if (newBody == Body)
        {
            return Result.Success();
        }

        Body = newBody;
        EditedAt = now;
        Raise(new NoteChanged(Id, Target));
        UpdateMentions();
        return Result.Success();
    }

    /// <summary>Os arquivos mudaram (o texto, não): a lista do alvo precisa se atualizar.</summary>
    public void Touch(DateTimeOffset now)
    {
        EditedAt = now;
        Raise(new NoteChanged(Id, Target));
    }

    public void SetPinned(bool pinned)
    {
        if (pinned == Pinned)
        {
            return;
        }

        Pinned = pinned;
        Raise(new NoteChanged(Id, Target));
    }

    /// <summary>O registro do alvo foi juntado em outro: a nota passa para o que ficou.</summary>
    public void MoveTo(string target)
    {
        var moved = ValidTarget(target);
        if (moved == Target)
        {
            return;
        }

        var from = Target;
        Target = moved;
        Raise(new NoteChanged(Id, from));
        Raise(new NoteChanged(Id, Target));
    }

    /// <summary>Confere se pode apagar e avisa; quem chama remove a nota (os arquivos ficam com ela, para restaurar).</summary>
    public Result Delete(Guid? editorId)
    {
        if (!IsAuthor(editorId))
        {
            return NoteErrors.NotAuthor;
        }

        Raise(new NoteDeleted(Id, Target));
        return Result.Success();
    }

    /// <summary>A nota voltou: a lista do alvo muda. Ninguém é avisado de novo de uma menção antiga.</summary>
    public void Restored() => Raise(new NoteChanged(Id, Target));

    public bool IsAuthor(Guid? userId) => userId is not null && userId == AuthorId;

    /// <summary>
    /// Quem a nota passaria a marcar com este texto e ainda não marca: são essas pessoas que precisam
    /// ser conferidas (fazer parte da equipe) antes de gravar. Quem já estava marcado não é conferido de
    /// novo, para a nota de alguém que saiu da empresa continuar editável.
    /// </summary>
    public IReadOnlyList<Guid> NewMentionsIn(string body) => Mentionable(body).Except(MentionedUserIds).ToList();

    private void UpdateMentions()
    {
        var previous = MentionedUserIds;
        var current = Mentionable(Body);
        var added = current.Except(previous).ToList();
        var removed = previous.Except(current).ToList();
        if (added.Count == 0 && removed.Count == 0)
        {
            return;
        }

        MentionedUserIds = current;
        if (added.Count > 0)
        {
            Raise(new NoteMentioned(Id, Target, AuthorId, added));
        }

        if (removed.Count > 0)
        {
            Raise(new NoteUnmentioned(Id, Target, removed));
        }
    }

    private List<Guid> Mentionable(string body) => Mentions.In(body).Where(userId => userId != AuthorId).ToList();

    private static string ValidTarget(string target) =>
        string.IsNullOrWhiteSpace(target) || target.Length > MaxTargetLength
            ? throw new ArgumentException("Alvo da nota vazio ou longo demais; valide antes.", nameof(target))
            : target;

    private static string ValidBody(string? body, bool allowEmpty)
    {
        var trimmed = body?.Trim() ?? string.Empty;
        return (trimmed.Length == 0 && !allowEmpty) || trimmed.Length > MaxBodyLength
            ? throw new ArgumentException("Texto da nota vazio ou longo demais; valide antes.", nameof(body))
            : trimmed;
    }
}

/// <summary>Um arquivo anexado a uma nota, na ordem em que aparece.</summary>
public sealed class NoteAttachment : Entity, ITenantOwned
{
    private NoteAttachment()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid NoteId { get; private set; }

    public Guid FileId { get; private set; }

    public int Position { get; private set; }

    public static NoteAttachment Create(Guid noteId, Guid fileId, int position) =>
        new() { NoteId = noteId, FileId = fileId, Position = position };

    public void MoveTo(int position) => Position = position;
}

/// <summary>Uma nota nasceu ou mudou (texto, arquivos, fixada): a lista do alvo mudou.</summary>
[DomainEvent("note.changed")]
public sealed record NoteChanged(Guid NoteId, string Target) : IDomainEvent;

/// <summary>
/// Uma nota nova no alvo (só ao escrever; corrigir, fixar e mover levantam só <see cref="NoteChanged"/>):
/// o app avisa quem acompanha o registro de um comentário novo, além das menções.
/// </summary>
/// <param name="AuthorId">Quem escreveu; nulo em nota do sistema.</param>
[DomainEvent("note.created")]
public sealed record NoteCreated(Guid NoteId, string Target, Guid? AuthorId) : IDomainEvent;

/// <summary>Uma nota foi apagada: a lista do alvo mudou e os avisos dela somem.</summary>
[DomainEvent("note.deleted")]
public sealed record NoteDeleted(Guid NoteId, string Target) : IDomainEvent;

/// <summary>Pessoas passaram a ser marcadas numa nota (ao escrever ou ao corrigir): é a deixa para avisá-las.</summary>
/// <param name="AuthorId">Quem escreveu a nota, isto é, quem marcou.</param>
/// <param name="UserIds">Só quem foi marcado agora; quem já estava marcado não se repete.</param>
[DomainEvent("note.mentioned")]
public sealed record NoteMentioned(Guid NoteId, string Target, Guid? AuthorId, IReadOnlyList<Guid> UserIds) : IDomainEvent;

/// <summary>Pessoas deixaram de ser marcadas numa nota: a menção saiu do texto.</summary>
[DomainEvent("note.unmentioned")]
public sealed record NoteUnmentioned(Guid NoteId, string Target, IReadOnlyList<Guid> UserIds) : IDomainEvent;

public static class NoteErrors
{
    public static readonly Error NotFound = Error.NotFound("notes.not_found", "Nota não encontrada.");

    /// <summary>Restaurar uma nota que está valendo, ou que quem pede não vê.</summary>
    public static readonly Error NotDeleted = Error.NotFound("notes.not_deleted", "Esta nota não está excluída.");

    public static readonly Error NotAuthor = Error.Forbidden("notes.not_author", "Só quem escreveu a nota pode alterá-la ou apagá-la.");

    /// <summary>O alvo não existe ou quem pede não pode vê-lo (não se diz qual dos dois).</summary>
    public static readonly Error TargetNotFound = Error.NotFound("notes.target_not_found", "Registro não encontrado.");

    public static readonly Error CannotWrite = Error.Forbidden("notes.cannot_write", "Você pode ler as notas daqui, mas não escrever.");

    /// <summary>Marcou quem não é da equipe (ou não existe). Vai no campo do texto, como os erros de formato.</summary>
    public static readonly Error MentionNotInTeam = Error.Validation(new Dictionary<string, string[]>
    {
        ["body"] = ["Só dá para marcar quem faz parte da equipe."],
    });

    /// <summary>Texto em branco numa nota sem arquivos: não sobraria nada.</summary>
    public static readonly Error Empty = Error.Validation(new Dictionary<string, string[]>
    {
        ["body"] = ["Escreva alguma coisa na nota ou anexe um arquivo."],
    });

    public static readonly Error TooLong = Error.Validation(new Dictionary<string, string[]>
    {
        ["body"] = [$"A nota pode ter até {Note.MaxBodyLength:N0} caracteres."],
    });

    public static readonly Error TooManyMentions = Error.Validation(new Dictionary<string, string[]>
    {
        ["body"] = [$"Marque até {Mentions.MaxPerNote} pessoas por nota."],
    });

    public static readonly Error TooManyFiles = Error.Validation(new Dictionary<string, string[]>
    {
        ["fileIds"] = [$"Uma nota leva até {Note.MaxAttachments} arquivos."],
    });

    /// <summary>O mesmo arquivo duas vezes, ou um arquivo que já está anexado em outro lugar.</summary>
    public static readonly Error FileAlreadyUsed = Error.Validation(new Dictionary<string, string[]>
    {
        ["fileIds"] = ["Um dos arquivos já está anexado. Envie de novo."],
    });
}
