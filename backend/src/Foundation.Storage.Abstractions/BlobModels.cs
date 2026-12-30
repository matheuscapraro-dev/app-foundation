namespace Foundation.Storage;

/// <summary>O que se sabe de um arquivo guardado, sem o conteúdo.</summary>
/// <param name="Sha256">Hash do conteúdo em hexadecimal minúsculo, quando foi gravado por esta biblioteca.</param>
/// <param name="Metadata">Metadados livres do app (chaves em minúsculas; nada sensível: vão em cabeçalho).</param>
public sealed record BlobInfo(
    BlobKey Key,
    long Size,
    string ContentType,
    string? ETag,
    string? Sha256,
    DateTimeOffset LastModified,
    IReadOnlyDictionary<string, string> Metadata);

/// <summary>Um arquivo aberto para leitura. Quem recebe fecha (o stream pode ser uma conexão aberta).</summary>
/// <param name="Length">Bytes que o stream vai entregar (o trecho, quando foi pedido um).</param>
public sealed class BlobContent(BlobInfo info, Stream content, long length) : IAsyncDisposable, IDisposable
{
    public BlobInfo Info { get; } = info;

    public Stream Content { get; } = content;

    public long Length { get; } = length;

    public ValueTask DisposeAsync() => Content.DisposeAsync();

    public void Dispose() => Content.Dispose();
}

/// <summary>Como gravar um arquivo.</summary>
/// <param name="ContentDisposition">
/// O cabeçalho que o arquivo devolve ao ser baixado (ex.: <see cref="ContentDisposition.Attachment"/>).
/// Nulo: o navegador decide.
/// </param>
public sealed record BlobWriteOptions(
    string ContentType,
    string? ContentDisposition = null,
    string? CacheControl = null,
    IReadOnlyDictionary<string, string>? Metadata = null,
    BlobTier Tier = BlobTier.Standard);

/// <summary>Classe de armazenamento: o infrequente é mais barato para guardar e mais caro para ler.</summary>
public enum BlobTier
{
    Standard = 0,

    /// <summary>Arquivo morto (no R2, mínimo de 30 dias e taxa por GB lido).</summary>
    Infrequent = 1,
}

/// <summary>Um trecho do arquivo, em bytes, com o fim incluído (como no cabeçalho <c>Range</c>).</summary>
public readonly record struct ByteRange(long From, long? To = null)
{
    public static ByteRange First(int bytes) => new(0, bytes - 1);
}
