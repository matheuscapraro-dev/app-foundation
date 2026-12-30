using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Foundation.Storage.Internal;

namespace Foundation.Storage.InMemory;

/// <summary>
/// Arquivos na memória do processo, para provas de unidade. Os links assinados têm o esquema
/// <c>memory:</c>: servem para conferir o que foi pedido, não para navegar.
/// </summary>
public sealed class InMemoryBlobStore(TimeProvider? timeProvider = null) : IBlobStore, IBlobUrlSigner
{
    private readonly ConcurrentDictionary<string, Entry> _blobs = new(StringComparer.Ordinal);
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    /// <summary>As chaves guardadas agora, em ordem.</summary>
    public IReadOnlyList<string> Keys => [.. _blobs.Keys.Order(StringComparer.Ordinal)];

    public async Task<BlobInfo> PutAsync(BlobKey key, Stream content, BlobWriteOptions options, CancellationToken cancellationToken)
    {
        var metadata = BlobMetadata.Normalize(options.Metadata);
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var info = new BlobInfo(
            key,
            bytes.LongLength,
            options.ContentType,
            $"\"{sha256[..32]}\"",
            sha256,
            _time.GetUtcNow(),
            metadata);
        _blobs[key.Value] = new Entry(bytes, info, options);
        return info;
    }

    public Task<BlobContent?> OpenReadAsync(BlobKey key, ByteRange? range, CancellationToken cancellationToken)
    {
        if (!_blobs.TryGetValue(key.Value, out var entry))
        {
            return Task.FromResult<BlobContent?>(null);
        }

        var (offset, length) = Ranges.Resolve(range, entry.Bytes.LongLength);
        var stream = new MemoryStream(entry.Bytes, (int)offset, (int)length, writable: false);
        return Task.FromResult<BlobContent?>(new BlobContent(entry.Info, stream, length));
    }

    public Task<BlobInfo?> GetInfoAsync(BlobKey key, CancellationToken cancellationToken) =>
        Task.FromResult(_blobs.TryGetValue(key.Value, out var entry) ? entry.Info : null);

    public Task DeleteAsync(BlobKey key, CancellationToken cancellationToken)
    {
        _blobs.TryRemove(key.Value, out _);
        return Task.CompletedTask;
    }

    public Task<BlobInfo?> CopyAsync(BlobKey from, BlobKey to, CancellationToken cancellationToken) =>
        this.CopyByStreamingAsync(from, to, cancellationToken);

    public Task<int> DeletePrefixAsync(BlobPrefix prefix, CancellationToken cancellationToken)
    {
        var removed = 0;
        foreach (var key in _blobs.Keys.Where(key => key.StartsWith(prefix.Value, StringComparison.Ordinal)))
        {
            if (_blobs.TryRemove(key, out _))
            {
                removed++;
            }
        }

        return Task.FromResult(removed);
    }

    public async IAsyncEnumerable<BlobListItem> ListAsync(BlobPrefix prefix, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var (key, entry) in _blobs.Where(pair => pair.Key.StartsWith(prefix.Value, StringComparison.Ordinal)).OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new BlobListItem(BlobKey.From(key), entry.Info.Size, entry.Info.LastModified, entry.Info.ETag);
        }

        await Task.CompletedTask;
    }

    public ValueTask<SignedRequest> SignDownloadAsync(BlobKey key, DownloadOptions options, CancellationToken cancellationToken) =>
        ValueTask.FromResult(new SignedRequest(
            new Uri($"memory:///{key.Value}?download={(options.Inline ? "inline" : "attachment")}"),
            "GET",
            new Dictionary<string, string>(),
            _time.GetUtcNow().Add(options.Lifetime)));

    public ValueTask<SignedRequest> SignUploadAsync(BlobKey key, UploadOptions options, CancellationToken cancellationToken) =>
        ValueTask.FromResult(new SignedRequest(
            new Uri($"memory:///{key.Value}"),
            "PUT",
            new Dictionary<string, string> { ["Content-Type"] = options.ContentType },
            _time.GetUtcNow().Add(options.Lifetime)));

    private sealed record Entry(byte[] Bytes, BlobInfo Info, BlobWriteOptions Options);
}
