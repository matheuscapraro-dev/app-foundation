namespace Foundation.Storage;

/// <summary>
/// Um container de arquivos (um bucket, ou parte dele, ou uma pasta no disco). Só bytes e chaves:
/// de quem é o arquivo, quem pode ver e por quanto tempo ele fica são decisões do app.
/// </summary>
/// <remarks>
/// Falhas do provedor chegam como <see cref="BlobStoreException"/>; arquivo que não existe não é
/// falha (as leituras devolvem nulo e apagar o que não existe não faz nada).
/// </remarks>
public interface IBlobStore
{
    /// <summary>
    /// Grava (ou substitui) o arquivo. O stream é lido até o fim e não é fechado. O SHA-256 do
    /// conteúdo é calculado e guardado junto.
    /// </summary>
    Task<BlobInfo> PutAsync(BlobKey key, Stream content, BlobWriteOptions options, CancellationToken cancellationToken);

    /// <summary>O conteúdo (inteiro ou um trecho), ou nulo se a chave não existe.</summary>
    Task<BlobContent?> OpenReadAsync(BlobKey key, ByteRange? range, CancellationToken cancellationToken);

    /// <summary>Tamanho, tipo e metadados, sem baixar o conteúdo; nulo se a chave não existe.</summary>
    Task<BlobInfo?> GetInfoAsync(BlobKey key, CancellationToken cancellationToken);

    Task DeleteAsync(BlobKey key, CancellationToken cancellationToken);

    /// <summary>
    /// Copia o arquivo para outra chave do mesmo container, com o tipo e os metadados, e devolve o
    /// novo; nulo se a origem não existe. Quem consegue (o S3) copia dentro do provedor, sem trazer os
    /// bytes; os outros leem e gravam (<see cref="BlobStoreExtensions.CopyByStreamingAsync"/>).
    /// </summary>
    Task<BlobInfo?> CopyAsync(BlobKey from, BlobKey to, CancellationToken cancellationToken);

    /// <summary>Apaga tudo sob o prefixo e diz quantos arquivos saíram.</summary>
    Task<int> DeletePrefixAsync(BlobPrefix prefix, CancellationToken cancellationToken);

    /// <summary>
    /// Os arquivos sob o prefixo, em ordem de chave, página por página do provedor. Tipo e metadados
    /// não vêm (no S3 custariam um pedido por arquivo): para eles, <see cref="GetInfoAsync"/>.
    /// </summary>
    IAsyncEnumerable<BlobListItem> ListAsync(BlobPrefix prefix, CancellationToken cancellationToken);
}

/// <summary>Lê o conteúdo inteiro, para arquivos pequenos (ex.: mandar por uma API que só aceita base64).</summary>
public static class BlobStoreExtensions
{
    /// <summary>A cópia de quem não copia sozinho: lê a origem e grava no destino, com tipo e metadados.</summary>
    public static async Task<BlobInfo?> CopyByStreamingAsync(this IBlobStore store, BlobKey from, BlobKey to, CancellationToken cancellationToken)
    {
        await using var source = await store.OpenReadAsync(from, null, cancellationToken);
        if (source is null)
        {
            return null;
        }

        // O hash é recalculado na gravação; os outros metadados vão como estão.
        var metadata = source.Info.Metadata
            .Where(pair => !string.Equals(pair.Key, "sha256", StringComparison.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        return await store.PutAsync(to, source.Content, new BlobWriteOptions(source.Info.ContentType, Metadata: metadata), cancellationToken);
    }

    public static Task<BlobContent?> OpenReadAsync(this IBlobStore store, BlobKey key, CancellationToken cancellationToken) =>
        store.OpenReadAsync(key, range: null, cancellationToken);

    public static async Task<byte[]?> ReadAllBytesAsync(this IBlobStore store, BlobKey key, CancellationToken cancellationToken)
    {
        await using var blob = await store.OpenReadAsync(key, range: null, cancellationToken);
        if (blob is null)
        {
            return null;
        }

        using var buffer = new MemoryStream(blob.Length is > 0 and <= int.MaxValue ? (int)blob.Length : 0);
        await blob.Content.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }
}
