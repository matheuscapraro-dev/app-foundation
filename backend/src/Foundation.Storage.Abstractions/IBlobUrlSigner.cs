namespace Foundation.Storage;

/// <summary>
/// Links temporários para o navegador baixar ou subir um arquivo direto no storage, sem os bytes
/// passarem pela API. Quem pede o link já conferiu a permissão: o link é a autorização, e vale para
/// qualquer um que o tiver até vencer. Por isso, prazos de minutos.
/// </summary>
public interface IBlobUrlSigner
{
    ValueTask<SignedRequest> SignDownloadAsync(BlobKey key, DownloadOptions options, CancellationToken cancellationToken);

    /// <summary>Um PUT para gravar o arquivo. O tipo é assinado: o envio com outro tipo é recusado.</summary>
    ValueTask<SignedRequest> SignUploadAsync(BlobKey key, UploadOptions options, CancellationToken cancellationToken);
}

/// <summary>Como baixar.</summary>
/// <param name="FileName">Nome que o navegador sugere ao salvar; nulo, o da chave.</param>
/// <param name="Inline">Mostrar na página (imagem, PDF) em vez de baixar.</param>
/// <param name="ContentType">Tipo a devolver no lugar do guardado (ex.: corrigir um tipo genérico).</param>
public sealed record DownloadOptions(TimeSpan Lifetime, string? FileName = null, bool Inline = false, string? ContentType = null);

/// <summary>Como subir.</summary>
public sealed record UploadOptions(TimeSpan Lifetime, string ContentType);

/// <summary>
/// O pedido que o navegador faz: método, endereço (absoluto, ou relativo à API no disco local) e os
/// cabeçalhos que precisam ir exatamente assim.
/// </summary>
public sealed record SignedRequest(Uri Url, string Method, IReadOnlyDictionary<string, string> Headers, DateTimeOffset ExpiresAt);
