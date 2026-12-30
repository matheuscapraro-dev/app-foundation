using Foundation.Domain;

namespace Foundation.Files;

/// <summary>O estado de um arquivo. Persistido como texto; não renomear os membros.</summary>
public enum StoredFileStatus
{
    /// <summary>O link de envio foi entregue; os bytes ainda não foram conferidos.</summary>
    Pending = 0,

    /// <summary>Conferido (tamanho e tipo pelos bytes) e pronto para uso.</summary>
    Available = 1,

    /// <summary>Não passou na conferência; os bytes já foram apagados.</summary>
    Rejected = 2,
}

/// <summary>
/// Um arquivo da empresa no storage: o que ele é (nome, tipo conferido, tamanho, hash), para que
/// serve (<see cref="Purpose"/>) e em que pé está. O arquivo não sabe a que está anexado: quem anexa
/// (uma tarefa, uma nota) guarda o id dele. Os bytes moram no storage, na <see cref="Key"/>.
/// </summary>
public sealed class StoredFile : AggregateRoot, ITenantOwned, IAuditable
{
    public const int MaxFileNameLength = 200;
    public const int MaxPurposeLength = 40;
    public const int MaxContentTypeLength = 150;

    private StoredFile()
    {
    }

    public Guid TenantId { get; private set; }

    /// <summary>O uso (ex.: <c>task.attachment</c>): decide limites, tipos aceitos e prefixo no storage.</summary>
    public string Purpose { get; private set; } = null!;

    /// <summary>Onde os bytes estão no storage. Montada pelo app, nunca com o nome que a pessoa deu.</summary>
    public string Key { get; private set; } = null!;

    /// <summary>O nome que a pessoa deu, limpo (sem pasta nem caracteres de controle). Só para mostrar e baixar.</summary>
    public string FileName { get; private set; } = null!;

    /// <summary>O tipo declarado no envio e, depois de conferido, o que os bytes confirmam.</summary>
    public string ContentType { get; private set; } = null!;

    public long Size { get; private set; }

    /// <summary>SHA-256 do conteúdo (hexadecimal), depois de conferido.</summary>
    public string? Sha256 { get; private set; }

    public StoredFileStatus Status { get; private set; }

    /// <summary>Quem enviou; só essa pessoa confirma o envio. Nulo quando veio do sistema.</summary>
    public Guid? UploadedBy { get; private set; }

    /// <summary>Até quando um envio pendente espera a confirmação; depois, a limpeza apaga.</summary>
    public DateTimeOffset? PendingUntil { get; private set; }

    public DateTimeOffset? AvailableAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    /// <summary>Reserva o lugar de um arquivo que o navegador vai enviar direto ao storage.</summary>
    public static StoredFile Reserve(
        Guid id,
        string purpose,
        string key,
        string fileName,
        string declaredContentType,
        long declaredSize,
        Guid? uploadedBy,
        DateTimeOffset pendingUntil) => new()
        {
            Id = id,
            Purpose = purpose,
            Key = key,
            FileName = fileName,
            ContentType = declaredContentType,
            Size = declaredSize,
            UploadedBy = uploadedBy,
            Status = StoredFileStatus.Pending,
            PendingUntil = pendingUntil,
        };

    /// <summary>Os bytes conferem: o arquivo fica disponível, com o tipo e o tamanho que o storage confirmou.</summary>
    public Result MarkAvailable(string contentType, long size, string? sha256, DateTimeOffset now)
    {
        if (Status == StoredFileStatus.Available)
        {
            return Result.Success();
        }

        if (Status != StoredFileStatus.Pending)
        {
            return FileErrors.NotPending;
        }

        Status = StoredFileStatus.Available;
        ContentType = contentType;
        Size = size;
        Sha256 = sha256;
        AvailableAt = now;
        PendingUntil = null;
        Raise(new FileAvailable(Id, Purpose, Size));
        return Result.Success();
    }

    /// <summary>Os bytes não passaram na conferência; quem chama já apagou do storage.</summary>
    public void Reject()
    {
        if (Status == StoredFileStatus.Pending)
        {
            Status = StoredFileStatus.Rejected;
            PendingUntil = null;
        }
    }

    /// <summary>Troca o nome que aparece e com que o arquivo é baixado; os bytes e a chave não mudam.</summary>
    /// <param name="fileName">Já limpo por quem chama (sem pasta, com a extensão do tipo).</param>
    public void Rename(string fileName) => FileName = fileName;

    /// <summary>Os bytes mudaram de lugar no storage (reorganização): quem chama já copiou para a chave nova.</summary>
    public void Relocate(string key) => Key = key;

    /// <summary>O arquivo vai sair: o storage é limpo depois (por evento), quem chama remove o registro.</summary>
    public void Delete() => Raise(new FileDeleted(Id, Key));
}

/// <summary>Um arquivo passou na conferência e está pronto para uso.</summary>
[DomainEvent("file.available")]
public sealed record FileAvailable(Guid FileId, string Purpose, long Size) : IDomainEvent;

/// <summary>Um arquivo saiu: os bytes no storage podem ser apagados.</summary>
[DomainEvent("file.deleted")]
public sealed record FileDeleted(Guid FileId, string Key) : IDomainEvent;

public static class FileErrors
{
    public static readonly Error NotFound = Error.NotFound("files.not_found", "Arquivo não encontrado.");

    public static readonly Error NotPending = Error.Conflict("files.not_pending", "Este envio já foi concluído ou recusado.");

    public static readonly Error Expired = Error.Conflict("files.expired", "O tempo para enviar este arquivo acabou. Tente de novo.");

    public static readonly Error NotUploaded = Error.Conflict("files.not_uploaded", "O arquivo não chegou ao storage. Tente enviar de novo.");

    public static readonly Error QuotaExceeded = Error.Conflict(
        "files.quota_exceeded",
        "O espaço de arquivos da empresa acabou. Apague arquivos que não são mais usados para enviar outros.");

    public static readonly Error TypeMismatch = Error.Validation(new Dictionary<string, string[]>
    {
        ["file"] = ["O conteúdo do arquivo não corresponde ao tipo dele."],
    });

    public static Error TooLarge(long maxBytes) => Error.Validation(new Dictionary<string, string[]>
    {
        ["file"] = [$"O arquivo passa de {maxBytes / (1024 * 1024)} MB, o limite para este envio."],
    });

    public static Error TypeNotAllowed(string accepted) => Error.Validation(new Dictionary<string, string[]>
    {
        ["file"] = [$"Este tipo de arquivo não é aceito aqui. Aceitos: {accepted}."],
    });
}
