using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Storage;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Files;

/// <summary>O pedido que o navegador faz para enviar o arquivo direto ao storage.</summary>
/// <param name="Url">Absoluto (R2) ou relativo à API (disco local, no desenvolvimento).</param>
/// <param name="Headers">Os cabeçalhos que precisam ir exatamente assim (o <c>Content-Type</c> é assinado).</param>
public sealed record UploadTarget(Uri Url, string Method, IReadOnlyDictionary<string, string> Headers, DateTimeOffset ExpiresAt);

/// <summary>Um envio reservado: o id do arquivo (para confirmar depois) e para onde mandar os bytes.</summary>
public sealed record FileUploadResponse(Guid FileId, UploadTarget Upload);

/// <summary>As regras de um uso, para a tela recusar antes de enviar.</summary>
/// <param name="Accept">Extensões e tipos aceitos, no formato do atributo <c>accept</c> do HTML.</param>
public sealed record FilePolicyResponse(string Purpose, long MaxBytes, IReadOnlyList<string> Accept, string AcceptedLabels);

/// <summary>
/// O ciclo de um arquivo enviado pela tela, igual para todo uso: reservar (regras do uso e cota da
/// empresa, link de envio), confirmar (os bytes chegaram, o tamanho bate e o conteúdo é do tipo
/// declarado) e entregar (link de download). Quem chama é o caso de uso do módulo dono do arquivo,
/// que já conferiu a permissão e grava tudo numa transação só.
/// </summary>
public sealed class FileUploads(
    IFilesDbContext db,
    IBlobStore storage,
    IBlobUrlSigner signer,
    IFileKeyLayout layout,
    ITenantContext tenant,
    ICurrentActor actor,
    IOptions<FilesOptions> options,
    TimeProvider timeProvider)
{
    private readonly FilesOptions _options = options.Value;

    public static FilePolicyResponse Describe(FilePolicy policy) => new(
        policy.Purpose,
        policy.MaxBytes,
        [.. policy.Accepts.SelectMany(type => type.Extensions.Append(type.ContentType)).Distinct()],
        policy.AcceptedLabels);

    /// <summary>Reserva o arquivo e devolve o link de envio. Não grava: quem chama faz o SaveChanges.</summary>
    /// <param name="destination">Onde o arquivo vai morar no storage (a pasta do registro), lido pelo <see cref="IFileKeyLayout"/> do app; nulo no layout padrão.</param>
    public async Task<Result<FileUploadResponse>> ReserveAsync(
        FilePolicy policy,
        object? destination,
        string fileName,
        string? contentType,
        long size,
        CancellationToken cancellationToken)
    {
        var reserved = await ReserveRecordAsync(policy, destination, fileName, contentType, size, cancellationToken);
        if (reserved.IsFailure)
        {
            return reserved.Error;
        }

        var file = reserved.Value;
        var upload = await signer.SignUploadAsync(
            BlobKey.From(file.Key),
            new UploadOptions(_options.UploadLinkLifetime, file.ContentType),
            cancellationToken);
        return new FileUploadResponse(file.Id, new UploadTarget(upload.Url, upload.Method, upload.Headers, upload.ExpiresAt));
    }

    /// <summary>
    /// Guarda uma cópia de um arquivo que já está no storage (um anexo, a mídia que chegou de fora) num
    /// uso novo, com as regras e a cota dele. A cópia é do provedor (no R2, sem os bytes saírem de lá).
    /// Grava a reserva antes de copiar: se algo parar no meio, a limpeza apaga a reserva e os bytes. O
    /// conteúdo copiado é conferido pelos bytes, como no envio direto.
    /// O resto (o arquivo disponível e quem o usa) quem chama grava.
    /// </summary>
    public async Task<Result<StoredFile>> CopyInAsync(
        FilePolicy policy,
        object? destination,
        BlobKey source,
        string fileName,
        string contentType,
        long size,
        CancellationToken cancellationToken)
    {
        var reserved = await ReserveRecordAsync(policy, destination, fileName, contentType, size, cancellationToken);
        if (reserved.IsFailure)
        {
            return reserved.Error;
        }

        var file = reserved.Value;
        await db.SaveChangesAsync(cancellationToken);
        var target = BlobKey.From(file.Key);
        var copied = await storage.CopyAsync(source, target, cancellationToken);
        if (copied is null)
        {
            file.Reject();
            return FileErrors.NotUploaded;
        }

        // A origem pode nunca ter sido conferida (a mídia que chegou de um canal, o anexo de um
        // e-mail): o conteúdo precisa ser do tipo, como no envio pela tela.
        var type = FileTypes.Resolve(file.FileName, file.ContentType);
        if (type is null || !await HasContentOfAsync(target, type, cancellationToken))
        {
            await storage.DeleteAsync(target, cancellationToken);
            file.Reject();
            return FileErrors.TypeMismatch;
        }

        var available = file.MarkAvailable(file.ContentType, copied.Size, copied.Sha256, timeProvider.GetUtcNow());
        return available.IsFailure ? available.Error : file;
    }

    /// <summary>As regras do uso e a cota; passando, o registro do arquivo a caminho (sem gravar).</summary>
    private async Task<Result<StoredFile>> ReserveRecordAsync(
        FilePolicy policy,
        object? destination,
        string fileName,
        string? contentType,
        long size,
        CancellationToken cancellationToken)
    {
        if (size > policy.MaxBytes)
        {
            return FileErrors.TooLarge(policy.MaxBytes);
        }

        if (policy.Accept(fileName, contentType) is not { } type)
        {
            return FileErrors.TypeNotAllowed(policy.AcceptedLabels);
        }

        // Conta o que está guardado e o que está a caminho: dois envios ao mesmo tempo não furam a cota.
        var used = await db.StoredFiles
            .Where(file => file.Status != StoredFileStatus.Rejected)
            .SumAsync(file => (long?)file.Size, cancellationToken) ?? 0;
        if (used + size > _options.QuotaBytes)
        {
            return FileErrors.QuotaExceeded;
        }

        var now = timeProvider.GetUtcNow();
        var tenantId = tenant.TenantId ?? throw new InvalidOperationException("Envio de arquivo fora de uma empresa.");
        var fileId = Guid.CreateVersion7();
        var cleanName = FileNames.Clean(fileName, type);
        var key = await layout.KeyForAsync(new FileKeyRequest(tenantId, fileId, policy, cleanName, destination), cancellationToken);
        var file = StoredFile.Reserve(
            fileId,
            policy.Purpose,
            key.Value,
            cleanName,
            type.ContentType,
            size,
            actor.UserId,
            now + _options.PendingLifetime);
        db.StoredFiles.Add(file);
        return file;
    }

    /// <summary>
    /// Confere o arquivo enviado e o deixa disponível. Recusado, os bytes saem do storage na hora e o
    /// registro fica como recusado (a limpeza o apaga). Não grava: quem chama faz o SaveChanges.
    /// </summary>
    public async Task<Result<StoredFile>> CompleteAsync(FilePolicy policy, Guid fileId, CancellationToken cancellationToken)
    {
        var file = await db.StoredFiles.FirstOrDefaultAsync(
            candidate => candidate.Id == fileId && candidate.Purpose == policy.Purpose,
            cancellationToken);
        // Só quem enviou confirma: o id de um envio alheio não serve para anexar.
        if (file is null || file.UploadedBy != actor.UserId)
        {
            return FileErrors.NotFound;
        }

        if (file.Status == StoredFileStatus.Available)
        {
            return file;
        }

        if (file.Status != StoredFileStatus.Pending)
        {
            return FileErrors.NotPending;
        }

        if (file.PendingUntil < timeProvider.GetUtcNow())
        {
            return FileErrors.Expired;
        }

        var key = BlobKey.From(file.Key);
        var info = await storage.GetInfoAsync(key, cancellationToken);
        if (info is null)
        {
            return FileErrors.NotUploaded;
        }

        var type = FileTypes.Resolve(file.FileName, file.ContentType);
        var verdict = info.Size > policy.MaxBytes ? FileErrors.TooLarge(policy.MaxBytes)
            : type is null || !policy.Accepts.Contains(type) ? FileErrors.TypeNotAllowed(policy.AcceptedLabels)
            : !await HasContentOfAsync(key, type, cancellationToken) ? FileErrors.TypeMismatch
            : null;
        if (verdict is not null)
        {
            await storage.DeleteAsync(key, cancellationToken);
            file.Reject();
            return verdict;
        }

        var available = file.MarkAvailable(type!.ContentType, info.Size, info.Sha256, timeProvider.GetUtcNow());
        return available.IsFailure ? available.Error : file;
    }

    /// <summary>O link para o navegador mostrar (imagem, PDF) ou baixar com o nome original.</summary>
    public async Task<Uri> DownloadUrlAsync(StoredFile file, bool inline, CancellationToken cancellationToken)
    {
        var showInline = inline && CanShowInline(file.ContentType);
        var link = await signer.SignDownloadAsync(
            BlobKey.From(file.Key),
            new DownloadOptions(_options.DownloadLinkLifetime, file.FileName, showInline, file.ContentType),
            cancellationToken);
        return link.Url;
    }

    /// <summary>
    /// Na página, só o que o navegador mostra sem executar nada: imagem e PDF. Texto e o resto vão
    /// como download, para um arquivo enviado nunca rodar como página do storage.
    /// </summary>
    public static bool CanShowInline(string contentType) =>
        contentType.StartsWith("image/", StringComparison.Ordinal) || contentType == FileTypes.Pdf.ContentType;

    private async Task<bool> HasContentOfAsync(BlobKey key, FileType type, CancellationToken cancellationToken)
    {
        await using var head = await storage.OpenReadAsync(key, ByteRange.First(FileTypes.SampleSize), cancellationToken);
        if (head is null)
        {
            return false;
        }

        var buffer = new byte[FileTypes.SampleSize];
        var read = 0;
        int chunk;
        while (read < buffer.Length && (chunk = await head.Content.ReadAsync(buffer.AsMemory(read), cancellationToken)) > 0)
        {
            read += chunk;
        }

        return FileTypes.Matches(type, buffer.AsSpan(0, read));
    }
}

