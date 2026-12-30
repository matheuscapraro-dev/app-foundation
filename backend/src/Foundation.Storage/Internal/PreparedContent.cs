using System.Security.Cryptography;

namespace Foundation.Storage.Internal;

/// <summary>
/// O conteúdo pronto para enviar a um provedor que precisa do tamanho e do hash antes do primeiro
/// byte (o S3 manda os dois em cabeçalho). Stream que não volta ao começo é copiado para um arquivo
/// temporário, que some ao fechar; o que volta é lido duas vezes, sem cópia.
/// </summary>
internal sealed class PreparedContent : IAsyncDisposable
{
    private const int BufferSize = 81920;

    private readonly Stream? _owned;

    private PreparedContent(Stream stream, long length, string sha256, Stream? owned)
    {
        Stream = stream;
        Length = length;
        Sha256 = sha256;
        _owned = owned;
    }

    public Stream Stream { get; }

    public long Length { get; }

    /// <summary>Hexadecimal minúsculo.</summary>
    public string Sha256 { get; }

    public static async Task<PreparedContent> PrepareAsync(Stream content, CancellationToken cancellationToken)
    {
        if (content.CanSeek)
        {
            var start = content.Position;
            var hash = await SHA256.HashDataAsync(content, cancellationToken);
            var length = content.Position - start;
            content.Position = start;
            return new PreparedContent(content, length, Convert.ToHexStringLower(hash), owned: null);
        }

        var temp = new FileStream(
            Path.Combine(Path.GetTempPath(), $"foundation-storage-{Guid.NewGuid():N}.tmp"),
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            BufferSize,
            FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        try
        {
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[BufferSize];
            int read;
            while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                hasher.AppendData(buffer, 0, read);
                await temp.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }

            await temp.FlushAsync(cancellationToken);
            var length = temp.Length;
            temp.Position = 0;
            return new PreparedContent(temp, length, Convert.ToHexStringLower(hasher.GetHashAndReset()), temp);
        }
        catch
        {
            await temp.DisposeAsync();
            throw;
        }
    }

    public ValueTask DisposeAsync() => _owned?.DisposeAsync() ?? ValueTask.CompletedTask;
}
