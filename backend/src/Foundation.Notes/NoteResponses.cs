namespace Foundation.Notes;

/// <summary>As notas de um alvo e o que quem vê pode fazer nele.</summary>
public sealed record NotesResponse(IReadOnlyList<NoteResponse> Items, bool CanWrite);

/// <summary>Uma nota como a tela mostra.</summary>
/// <param name="Body">O texto com as menções no formato <c>&lt;@id&gt;</c>; os nomes vêm em <paramref name="Mentioned"/>.</param>
/// <param name="Author">Nulo quando a conta de quem escreveu foi apagada.</param>
/// <param name="Receipts">Só para quem escreveu: o aviso de cada pessoa marcada, na ordem do texto.</param>
/// <param name="MentionsYouUnread">Quem vê foi marcado e ainda não leu o aviso.</param>
/// <param name="CanEdit">Quem vê escreveu a nota (corrige e apaga).</param>
public sealed record NoteResponse(
    Guid Id,
    string Target,
    string Body,
    bool Pinned,
    NotePersonResponse? Author,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    IReadOnlyList<NotePersonResponse> Mentioned,
    IReadOnlyList<NoteFileResponse> Files,
    IReadOnlyList<MentionReceiptResponse>? Receipts,
    bool MentionsYouUnread,
    bool CanEdit);

/// <param name="Name">O nome atual; <see cref="Mentions.RemovedPerson"/> quando a conta foi apagada.</param>
public sealed record NotePersonResponse(Guid Id, string Name);

/// <param name="Inline">A tela pode mostrar (imagem, PDF) em vez de só baixar.</param>
public sealed record NoteFileResponse(Guid Id, string FileName, string ContentType, long Size, bool Inline);

/// <summary>Em que pé está o aviso de uma pessoa marcada. Persistido só na resposta; o nome é contrato com o front.</summary>
public enum MentionReceiptStatus
{
    /// <summary>A pessoa é da equipe e o aviso ainda está a caminho.</summary>
    Pending = 0,

    /// <summary>O aviso chegou ao sino.</summary>
    Notified = 1,

    /// <summary>A pessoa viu o aviso na lista.</summary>
    Seen = 2,

    /// <summary>A pessoa abriu o aviso (ou as notas do alvo).</summary>
    Read = 3,

    /// <summary>A pessoa saiu da equipe sem ler: não será mais avisada.</summary>
    NotNotified = 4,
}

public sealed record MentionReceiptResponse(
    Guid UserId,
    MentionReceiptStatus Status,
    DateTimeOffset? NotifiedAt,
    DateTimeOffset? SeenAt,
    DateTimeOffset? ReadAt,
    DateTimeOffset? EmailedAt);

/// <summary>Uma pessoa que pode ser marcada (membro ativo da empresa).</summary>
public sealed record MentionablePersonResponse(Guid Id, string Name, string Email);
