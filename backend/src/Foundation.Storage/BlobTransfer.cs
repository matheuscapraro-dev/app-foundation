namespace Foundation.Storage;

/// <summary>Quanto uma cópia entre containers moveu.</summary>
public sealed record BlobTransferResult(int Copied, int Skipped, long Bytes);

/// <summary>
/// Copia arquivos de um container para outro (ex.: do volume do servidor para o R2, ou entre
/// provedores numa troca). Idempotente: o que já existe no destino fica como está, então pode ser
/// interrompida e rodada de novo. Tipo e metadados vão junto; o hash é recalculado no destino.
/// </summary>
public static class BlobTransfer
{
    public static async Task<BlobTransferResult> CopyAllAsync(
        IBlobStore source,
        IBlobStore target,
        BlobPrefix prefix,
        CancellationToken cancellationToken)
    {
        var (copied, skipped, bytes) = (0, 0, 0L);
        await foreach (var item in source.ListAsync(prefix, cancellationToken))
        {
            if (await target.GetInfoAsync(item.Key, cancellationToken) is not null)
            {
                skipped++;
                continue;
            }

            await using var blob = await source.OpenReadAsync(item.Key, range: null, cancellationToken);
            if (blob is null)
            {
                // Apagado entre a listagem e a leitura: nada a copiar.
                continue;
            }

            var info = await target.PutAsync(
                item.Key,
                blob.Content,
                new BlobWriteOptions(blob.Info.ContentType, Metadata: blob.Info.Metadata),
                cancellationToken);
            copied++;
            bytes += info.Size;
        }

        return new BlobTransferResult(copied, skipped, bytes);
    }
}
