namespace Foundation.Storage.Internal;

internal static class Ranges
{
    /// <summary>
    /// O trecho pedido, recortado ao tamanho do arquivo, como deslocamento e quantidade. Trecho que
    /// começa depois do fim é pedido inválido (o HTTP devolveria 416).
    /// </summary>
    public static (long Offset, long Length) Resolve(ByteRange? range, long size)
    {
        if (range is not { } requested)
        {
            return (0, size);
        }

        if (requested.From < 0 || (requested.To is { } end && end < requested.From))
        {
            throw new ArgumentOutOfRangeException(nameof(range), "Trecho de bytes inválido.");
        }

        if (requested.From >= size)
        {
            return size == 0
                ? (0, 0)
                : throw new BlobStoreException(BlobErrorKind.Rejected, "O trecho pedido começa depois do fim do arquivo.");
        }

        var last = Math.Min(requested.To ?? size - 1, size - 1);
        return (requested.From, last - requested.From + 1);
    }
}
