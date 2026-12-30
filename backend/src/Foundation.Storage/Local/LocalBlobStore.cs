using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Foundation.Storage.Internal;

namespace Foundation.Storage.Local;

/// <summary>
/// Arquivos numa pasta do disco: desenvolvimento, provas e servidor único com volume. O conteúdo fica
/// no caminho da chave e o tipo, o hash e os metadados num JSON em <c>.meta/</c> (o disco não guarda
/// isso; nenhuma chave começa com ponto, então não há colisão). A gravação vai para um arquivo
/// temporário e troca de nome no fim: quem lê nunca vê um arquivo pela metade.
/// </summary>
/// <remarks>
/// Lê também o formato anterior a esta biblioteca (o tipo num <c>{chave}.content-type</c> ao lado),
/// para pastas que já tinham arquivos continuarem servindo sem migração.
/// </remarks>
internal sealed class LocalBlobStore(string container, string root, LocalBlobLinks links, TimeProvider timeProvider) : IBlobStore, IBlobUrlSigner
{
    private const int BufferSize = 81920;
    private const string TempSuffix = ".uploading";
    private const string MetaFolder = ".meta";
    private const string LegacyContentTypeSuffix = ".content-type";

    private readonly string _root = Path.GetFullPath(root);

    public async Task<BlobInfo> PutAsync(BlobKey key, Stream content, BlobWriteOptions options, CancellationToken cancellationToken)
    {
        var metadata = BlobMetadata.Normalize(options.Metadata);
        var path = BlobPath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = $"{path}.{Guid.NewGuid():N}{TempSuffix}";

        string sha256;
        long size;
        try
        {
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
            {
                using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[BufferSize];
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    hasher.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }

                sha256 = Convert.ToHexStringLower(hasher.GetHashAndReset());
                size = file.Length;
            }

            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            DeleteIfExists(temp);
            throw;
        }

        var stored = new StoredMeta(options.ContentType, options.ContentDisposition, options.CacheControl, sha256, new Dictionary<string, string>(metadata));
        var metaPath = MetaPath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(metaPath)!);
        await File.WriteAllBytesAsync(metaPath, JsonSerializer.SerializeToUtf8Bytes(stored, LocalBlobJson.Default.StoredMeta), cancellationToken);
        DeleteIfExists(path + LegacyContentTypeSuffix);

        return ToInfo(key, stored, size, File.GetLastWriteTimeUtc(path));
    }

    public async Task<BlobContent?> OpenReadAsync(BlobKey key, ByteRange? range, CancellationToken cancellationToken)
    {
        var info = await GetInfoAsync(key, cancellationToken);
        if (info is null)
        {
            return null;
        }

        FileStream file;
        try
        {
            file = new FileStream(BlobPath(key), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, BufferSize, useAsync: true);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        var (offset, length) = Ranges.Resolve(range, file.Length);
        if (range is null)
        {
            // O arquivo inteiro sai como FileStream: dá para posicionar (o HTTP atende Range sozinho).
            return new BlobContent(info, file, length);
        }

        file.Position = offset;
        return new BlobContent(info, new SliceStream(file, length), length);
    }

    public async Task<BlobInfo?> GetInfoAsync(BlobKey key, CancellationToken cancellationToken)
    {
        var file = new FileInfo(BlobPath(key));
        if (!file.Exists)
        {
            return null;
        }

        var metaPath = MetaPath(key);
        if (File.Exists(metaPath))
        {
            var stored = JsonSerializer.Deserialize(await File.ReadAllBytesAsync(metaPath, cancellationToken), LocalBlobJson.Default.StoredMeta)!;
            return ToInfo(key, stored, file.Length, file.LastWriteTimeUtc);
        }

        // Formato anterior: só o tipo, ao lado; sem hash nem metadados.
        var legacyType = file.FullName + LegacyContentTypeSuffix;
        var contentType = File.Exists(legacyType) ? (await File.ReadAllTextAsync(legacyType, cancellationToken)).Trim() : "application/octet-stream";
        return new BlobInfo(key, file.Length, contentType, ETag: null, Sha256: null, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero), new Dictionary<string, string>());
    }

    public Task DeleteAsync(BlobKey key, CancellationToken cancellationToken)
    {
        var path = BlobPath(key);
        DeleteIfExists(path);
        DeleteIfExists(path + LegacyContentTypeSuffix);
        DeleteIfExists(MetaPath(key));
        return Task.CompletedTask;
    }

    public Task<BlobInfo?> CopyAsync(BlobKey from, BlobKey to, CancellationToken cancellationToken) =>
        this.CopyByStreamingAsync(from, to, cancellationToken);

    public async Task<int> DeletePrefixAsync(BlobPrefix prefix, CancellationToken cancellationToken)
    {
        var removed = 0;
        await foreach (var item in ListAsync(prefix, cancellationToken))
        {
            await DeleteAsync(item.Key, cancellationToken);
            removed++;
        }

        return removed;
    }

    public async IAsyncEnumerable<BlobListItem> ListAsync(BlobPrefix prefix, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // O prefixo termina numa pasta ("a/b/"): começa dela, sem varrer o resto.
        var directory = prefix.IsRoot ? _root : Path.Combine(_root, prefix.Value.TrimEnd('/').Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(directory))
        {
            yield break;
        }

        var keys = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(path => !path.EndsWith(TempSuffix, StringComparison.Ordinal) && !path.EndsWith(LegacyContentTypeSuffix, StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(_root, path).Replace(Path.DirectorySeparatorChar, '/'))
            // A pasta dos metadados (e qualquer outra que comece com ponto) não é chave.
            .Where(relative => IsKey(relative) && relative.StartsWith(prefix.Value, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        foreach (var value in keys)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = new FileInfo(Path.Combine(_root, value.Replace('/', Path.DirectorySeparatorChar)));
            if (file.Exists)
            {
                yield return new BlobListItem(BlobKey.From(value), file.Length, file.LastWriteTimeUtc, ETag: null);
            }
        }

        await Task.CompletedTask;

        static bool IsKey(string relative) => BlobKey.TryParse(relative, out _);
    }

    public ValueTask<SignedRequest> SignDownloadAsync(BlobKey key, DownloadOptions options, CancellationToken cancellationToken)
    {
        var fileName = options.FileName ?? key.Value[(key.Value.LastIndexOf('/') + 1)..];
        var disposition = options.Inline ? ContentDisposition.Inline(fileName) : ContentDisposition.Attachment(fileName);
        return ValueTask.FromResult(links.Sign(new LocalBlobLink(container, key, "GET", ExpiresIn(options.Lifetime), options.ContentType, disposition)));
    }

    public ValueTask<SignedRequest> SignUploadAsync(BlobKey key, UploadOptions options, CancellationToken cancellationToken) =>
        ValueTask.FromResult(links.Sign(new LocalBlobLink(container, key, "PUT", ExpiresIn(options.Lifetime), options.ContentType, ContentDisposition: null)));

    private DateTimeOffset ExpiresIn(TimeSpan lifetime) => timeProvider.GetUtcNow().Add(lifetime);

    private static BlobInfo ToInfo(BlobKey key, StoredMeta stored, long size, DateTime lastWriteUtc) =>
        new(key, size, stored.ContentType, ETag: $"\"{stored.Sha256[..32]}\"", stored.Sha256, new DateTimeOffset(lastWriteUtc, TimeSpan.Zero), stored.Metadata);

    private string BlobPath(BlobKey key) => Inside(key.Value);

    private string MetaPath(BlobKey key) => Inside($"{MetaFolder}/{key.Value}.json");

    /// <summary>
    /// Apagar o que não existe não é erro (nem quando a pasta também não existe).
    /// </summary>
    private static void DeleteIfExists(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    /// <summary>A chave já é validada (sem "..", sem barra no começo); a conferência aqui é uma segunda trava.</summary>
    private string Inside(string relative)
    {
        var path = Path.GetFullPath(Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar)));
        return path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? path
            : throw new ArgumentException("Chave de arquivo fora da pasta do storage.", nameof(relative));
    }

    internal sealed record StoredMeta(string ContentType, string? ContentDisposition, string? CacheControl, string Sha256, Dictionary<string, string> Metadata);
}

[JsonSerializable(typeof(LocalBlobStore.StoredMeta))]
internal sealed partial class LocalBlobJson : JsonSerializerContext;
