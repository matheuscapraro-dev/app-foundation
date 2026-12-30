using System.Net;
using System.Runtime.CompilerServices;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Foundation.Storage.Internal;
using S3ByteRange = Amazon.S3.Model.ByteRange;

namespace Foundation.Storage.S3;

/// <summary>
/// Um bucket S3 (ou parte dele). Bucket privado: o navegador só chega aos arquivos por URL
/// pré-assinada, depois de o app conferir a permissão. O tamanho e o SHA-256 são calculados antes do
/// envio e o SHA-256 fica em <c>x-amz-meta-sha256</c>: com o payload sem assinatura (exigência do
/// R2), é ele que prova depois que o arquivo é o mesmo.
/// </summary>
internal sealed class S3BlobStore(IAmazonS3 client, S3BlobOptions options, TimeProvider timeProvider) : IBlobStore, IBlobUrlSigner, IDisposable
{
    private const string Sha256Header = "x-amz-meta-" + BlobMetadata.Sha256Key;
    private const string MetaPrefix = "x-amz-meta-";

    private readonly string _prefix = NormalizePrefix(options.Prefix);
    private readonly bool _https = options.Endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    public async Task<BlobInfo> PutAsync(BlobKey key, Stream content, BlobWriteOptions writeOptions, CancellationToken cancellationToken)
    {
        var metadata = BlobMetadata.Normalize(writeOptions.Metadata);
        await using var prepared = await PreparedContent.PrepareAsync(content, cancellationToken);
        var request = new PutObjectRequest
        {
            BucketName = options.Bucket,
            Key = Physical(key),
            InputStream = prepared.Stream,
            ContentType = writeOptions.ContentType,
            AutoCloseStream = false,
            // O R2 não implementa o streaming SigV4 (nem o "unsigned payload trailer" do SDK 4). Em HTTPS o
            // corpo vai sem assinatura, protegido pelo TLS e conferível pelo SHA-256 guardado; em HTTP (MinIO
            // local) o SDK precisa assinar, e com stream posicionável ele consegue.
            DisablePayloadSigning = _https,
            DisableDefaultChecksumValidation = true,
            StorageClass = writeOptions.Tier == BlobTier.Infrequent ? S3StorageClass.StandardInfrequentAccess : S3StorageClass.Standard,
        };
        request.Headers.ContentLength = prepared.Length;
        if (writeOptions.ContentDisposition is { } disposition)
        {
            request.Headers.ContentDisposition = disposition;
        }

        if (writeOptions.CacheControl is { } cacheControl)
        {
            request.Headers.CacheControl = cacheControl;
        }

        request.Metadata.Add(BlobMetadata.Sha256Key, prepared.Sha256);
        foreach (var (name, value) in metadata)
        {
            request.Metadata.Add(name, value);
        }

        var response = await CallAsync(() => client.PutObjectAsync(request, cancellationToken), cancellationToken);
        return new BlobInfo(key, prepared.Length, writeOptions.ContentType, response.ETag, prepared.Sha256, timeProvider.GetUtcNow(), metadata);
    }

    public async Task<BlobContent?> OpenReadAsync(BlobKey key, Foundation.Storage.ByteRange? range, CancellationToken cancellationToken)
    {
        var request = new GetObjectRequest { BucketName = options.Bucket, Key = Physical(key) };
        if (range is { } requested)
        {
            request.ByteRange = new S3ByteRange($"bytes={requested.From}-{requested.To?.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        try
        {
            var response = await CallAsync(() => client.GetObjectAsync(request, cancellationToken), cancellationToken);
            var info = ToInfo(key, response.ContentLength, response.Headers.ContentType, response.ETag, response.LastModified, response.Metadata);
            if (range is not null && response.ContentRange is { } contentRange && TotalSize(contentRange) is { } total)
            {
                info = info with { Size = total };
            }

            return new BlobContent(info, response.ResponseStream, response.ContentLength);
        }
        catch (BlobNotFound)
        {
            return null;
        }
    }

    public async Task<BlobInfo?> GetInfoAsync(BlobKey key, CancellationToken cancellationToken)
    {
        try
        {
            var response = await CallAsync(
                () => client.GetObjectMetadataAsync(new GetObjectMetadataRequest { BucketName = options.Bucket, Key = Physical(key) }, cancellationToken),
                cancellationToken);
            return ToInfo(key, response.ContentLength, response.Headers.ContentType, response.ETag, response.LastModified, response.Metadata);
        }
        catch (BlobNotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(BlobKey key, CancellationToken cancellationToken)
    {
        try
        {
            await CallAsync(() => client.DeleteObjectAsync(options.Bucket, Physical(key), cancellationToken), cancellationToken);
        }
        catch (BlobNotFound)
        {
            // Apagar o que não existe não é erro (o S3 já devolve 204; outros compatíveis, 404).
        }
    }

    /// <summary>Cópia dentro do bucket (CopyObject): os bytes não saem do provedor; tipo e metadados vão junto.</summary>
    public async Task<BlobInfo?> CopyAsync(BlobKey from, BlobKey to, CancellationToken cancellationToken)
    {
        var request = new CopyObjectRequest
        {
            SourceBucket = options.Bucket,
            SourceKey = Physical(from),
            DestinationBucket = options.Bucket,
            DestinationKey = Physical(to),
            MetadataDirective = S3MetadataDirective.COPY,
        };

        try
        {
            await CallAsync(() => client.CopyObjectAsync(request, cancellationToken), cancellationToken);
        }
        catch (BlobNotFound)
        {
            return null;
        }

        return await GetInfoAsync(to, cancellationToken);
    }

    public async Task<int> DeletePrefixAsync(BlobPrefix prefix, CancellationToken cancellationToken)
    {
        var removed = 0;
        var batch = new List<KeyVersion>(1000);
        await foreach (var key in ListPhysicalAsync(prefix, cancellationToken))
        {
            batch.Add(new KeyVersion { Key = key });
            // Mil é o máximo de um DeleteObjects (e o tamanho de uma página da listagem).
            if (batch.Count == 1000)
            {
                removed += await DeleteBatchAsync(batch, cancellationToken);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            removed += await DeleteBatchAsync(batch, cancellationToken);
        }

        return removed;
    }

    public async IAsyncEnumerable<BlobListItem> ListAsync(BlobPrefix prefix, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var request = new ListObjectsV2Request { BucketName = options.Bucket, Prefix = _prefix + prefix.Value };
        ListObjectsV2Response page;
        do
        {
            page = await CallAsync(() => client.ListObjectsV2Async(request, cancellationToken), cancellationToken);
            foreach (var item in page.S3Objects ?? [])
            {
                if (BlobKey.TryParse(item.Key[_prefix.Length..], out var key))
                {
                    yield return new BlobListItem(key, item.Size ?? 0, ToOffset(item.LastModified), item.ETag);
                }
            }

            request.ContinuationToken = page.NextContinuationToken;
        }
        while (page.IsTruncated == true);
    }

    public async ValueTask<SignedRequest> SignDownloadAsync(BlobKey key, DownloadOptions downloadOptions, CancellationToken cancellationToken)
    {
        var expiresAt = timeProvider.GetUtcNow().Add(downloadOptions.Lifetime);
        var request = NewPresign(key, HttpVerb.GET, expiresAt);
        var fileName = downloadOptions.FileName ?? key.Value[(key.Value.LastIndexOf('/') + 1)..];
        request.ResponseHeaderOverrides.ContentDisposition = downloadOptions.Inline
            ? ContentDisposition.Inline(fileName)
            : ContentDisposition.Attachment(fileName);
        if (downloadOptions.ContentType is { } contentType)
        {
            request.ResponseHeaderOverrides.ContentType = contentType;
        }

        var url = await client.GetPreSignedURLAsync(request);
        return new SignedRequest(new Uri(url), "GET", new Dictionary<string, string>(), expiresAt);
    }

    public async ValueTask<SignedRequest> SignUploadAsync(BlobKey key, UploadOptions uploadOptions, CancellationToken cancellationToken)
    {
        var expiresAt = timeProvider.GetUtcNow().Add(uploadOptions.Lifetime);
        var request = NewPresign(key, HttpVerb.PUT, expiresAt);
        // Assinado: o PUT com outro Content-Type é recusado (403), então o tipo declarado é o gravado.
        request.ContentType = uploadOptions.ContentType;
        var url = await client.GetPreSignedURLAsync(request);
        return new SignedRequest(new Uri(url), "PUT", new Dictionary<string, string> { ["Content-Type"] = uploadOptions.ContentType }, expiresAt);
    }

    public void Dispose() => client.Dispose();

    private GetPreSignedUrlRequest NewPresign(BlobKey key, HttpVerb verb, DateTimeOffset expiresAt) => new()
    {
        BucketName = options.Bucket,
        Key = Physical(key),
        Verb = verb,
        Expires = expiresAt.UtcDateTime,
        Protocol = _https ? Protocol.HTTPS : Protocol.HTTP,
    };

    private async Task<int> DeleteBatchAsync(List<KeyVersion> keys, CancellationToken cancellationToken)
    {
        var response = await CallAsync(
            () => client.DeleteObjectsAsync(new DeleteObjectsRequest { BucketName = options.Bucket, Objects = [.. keys], Quiet = true }, cancellationToken),
            cancellationToken);
        if (response.DeleteErrors is { Count: > 0 } errors)
        {
            throw new BlobStoreException(BlobErrorKind.Unavailable, $"O provedor não apagou {errors.Count} arquivo(s) (ex.: {errors[0].Code}).");
        }

        return keys.Count;
    }

    /// <summary>
    /// As chaves cruas sob o prefixo, inclusive as que não seriam uma <see cref="BlobKey"/> válida
    /// (gravadas por outro sistema no mesmo bucket): apagar um prefixo não deixa nada para trás.
    /// </summary>
    private async IAsyncEnumerable<string> ListPhysicalAsync(BlobPrefix prefix, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var request = new ListObjectsV2Request { BucketName = options.Bucket, Prefix = _prefix + prefix.Value };
        ListObjectsV2Response page;
        do
        {
            page = await CallAsync(() => client.ListObjectsV2Async(request, cancellationToken), cancellationToken);
            foreach (var item in page.S3Objects ?? [])
            {
                yield return item.Key;
            }

            request.ContinuationToken = page.NextContinuationToken;
        }
        while (page.IsTruncated == true);
    }

    private string Physical(BlobKey key) => _prefix + key.Value;

    private static BlobInfo ToInfo(BlobKey key, long? length, string? contentType, string? etag, DateTime? lastModified, MetadataCollection metadata)
    {
        string? sha256 = null;
        var custom = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in metadata.Keys)
        {
            var bare = name.StartsWith(MetaPrefix, StringComparison.OrdinalIgnoreCase) ? name[MetaPrefix.Length..].ToLowerInvariant() : name.ToLowerInvariant();
            if (string.Equals(name, Sha256Header, StringComparison.OrdinalIgnoreCase) || bare == BlobMetadata.Sha256Key)
            {
                sha256 = metadata[name];
            }
            else
            {
                custom[bare] = metadata[name];
            }
        }

        return new BlobInfo(key, length ?? 0, contentType ?? "application/octet-stream", etag, sha256, ToOffset(lastModified), custom);
    }

    private static DateTimeOffset ToOffset(DateTime? value) =>
        value is { } date ? new DateTimeOffset(date.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : date.ToUniversalTime()) : DateTimeOffset.MinValue;

    /// <summary>O tamanho total do arquivo num <c>Content-Range: bytes 0-99/1234</c>.</summary>
    private static long? TotalSize(string contentRange) =>
        contentRange.LastIndexOf('/') is var slash and > 0
        && long.TryParse(contentRange.AsSpan(slash + 1), System.Globalization.CultureInfo.InvariantCulture, out var total)
            ? total
            : null;

    private static string NormalizePrefix(string prefix) =>
        string.IsNullOrWhiteSpace(prefix) ? string.Empty : BlobPrefix.From(prefix.Trim('/') + "/").Value;

    /// <summary>
    /// Chama o SDK e traduz as falhas para o vocabulário da biblioteca. 404 vira <see cref="BlobNotFound"/>,
    /// que cada operação decide como tratar (leitura devolve nulo; apagar ignora).
    /// </summary>
    private static async Task<T> CallAsync<T>(Func<Task<T>> call, CancellationToken cancellationToken)
    {
        try
        {
            return await call();
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound && exception.ErrorCode != "NoSuchBucket")
        {
            throw new BlobNotFound();
        }
        catch (AmazonServiceException exception)
        {
            throw new BlobStoreException(KindOf(exception.StatusCode), $"O provedor S3 recusou o pedido: {(int)exception.StatusCode} {exception.ErrorCode}.", exception);
        }
        catch (AmazonClientException exception)
        {
            throw new BlobStoreException(BlobErrorKind.Unavailable, "Não foi possível falar com o provedor S3.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new BlobStoreException(BlobErrorKind.Unavailable, "Não foi possível falar com o provedor S3.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BlobStoreException(BlobErrorKind.Unavailable, "O provedor S3 não respondeu a tempo.", exception);
        }
    }

    private static BlobErrorKind KindOf(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => BlobErrorKind.Unauthorized,
        HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable => BlobErrorKind.Throttled,
        >= HttpStatusCode.InternalServerError => BlobErrorKind.Unavailable,
        _ => BlobErrorKind.Rejected,
    };

    private sealed class BlobNotFound : Exception;
}
