using System.Net;
using System.Net.Http.Headers;
using Amazon.S3;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Foundation.Storage.S3;

namespace Foundation.Storage.Tests;

/// <summary>
/// O provedor S3 contra um servidor S3 de verdade (RustFS em Docker): o mesmo contrato dos outros, mais as URLs
/// pré-assinadas usadas por um cliente HTTP comum. Sem Docker, as provas são puladas com o motivo.
/// O R2 recusa coisas que o MinIO aceita (streaming SigV4, checksums novos): os ajustes ficam no
/// <see cref="S3BlobStore"/> e a conferência final é no R2, depois do deploy.
/// </summary>
public sealed class S3BlobStoreTests(S3Server server) : BlobStoreContract, IClassFixture<S3Server>
{
    protected override IBlobStore Store => server.Store;

    [Fact]
    public async Task A_presigned_upload_and_download_work_from_a_plain_http_client()
    {
        var key = Key("deals/contrato.pdf");
        var upload = await server.Signer.SignUploadAsync(key, new UploadOptions(TimeSpan.FromMinutes(5), "application/pdf"), Ct);

        using var http = new HttpClient();
        using var body = new ByteArrayContent("%PDF-1.7 contrato"u8.ToArray());
        body.Headers.ContentType = new MediaTypeHeaderValue(upload.Headers["Content-Type"]);
        var put = await http.PutAsync(upload.Url, body, Ct);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var download = await server.Signer.SignDownloadAsync(key, new DownloadOptions(TimeSpan.FromMinutes(5), "Contrato assinado.pdf"), Ct);
        var get = await http.GetAsync(download.Url, Ct);
        Assert.Equal("%PDF-1.7 contrato"u8.ToArray(), await get.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal("Contrato assinado.pdf", get.Content.Headers.ContentDisposition?.FileNameStar);
    }

    [Fact]
    public async Task A_presigned_upload_refuses_another_content_type()
    {
        var upload = await server.Signer.SignUploadAsync(Key("tipo.pdf"), new UploadOptions(TimeSpan.FromMinutes(5), "application/pdf"), Ct);

        using var http = new HttpClient();
        using var body = new ByteArrayContent("<html>"u8.ToArray());
        body.Headers.ContentType = new MediaTypeHeaderValue("text/html");
        var put = await http.PutAsync(upload.Url, body, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);
    }

    [Fact]
    public async Task A_wrong_secret_is_an_authorization_failure_not_a_missing_file()
    {
        var store = server.StoreWith(secretKey: "errada");

        var failure = await Assert.ThrowsAsync<BlobStoreException>(() => store.GetInfoAsync(Key("x.txt"), Ct));
        Assert.Equal(BlobErrorKind.Unauthorized, failure.Kind);
    }
}

/// <summary>
/// Um servidor S3 de verdade com um bucket, em Docker: o RustFS, compatível com o MinIO (a imagem
/// oficial do MinIO saiu do Docker Hub). <c>FOUNDATION_TEST_S3</c> aponta para um já no ar
/// (<c>http://host:porta|chave|segredo</c>).
/// </summary>
public sealed class S3Server : IAsyncLifetime
{
    private const string Bucket = "foundation-tests";
    private const string Image = "rustfs/rustfs:1.0.1";
    private const int Port = 9000;
    private const string AccessKey = "foundation-tests";
    private const string SecretKey = "foundation-tests-secret";

    private IContainer? _container;
    private string? _unavailable;
    private S3BlobOptions? _options;
    private S3BlobStore? _store;

    public IBlobStore Store => Ready().Store;

    public IBlobUrlSigner Signer => Ready().Store;

    public async ValueTask InitializeAsync()
    {
        string endpoint, accessKey, secretKey;
        if (Environment.GetEnvironmentVariable("FOUNDATION_TEST_S3") is { Length: > 0 } configured)
        {
            var parts = configured.Split('|');
            (endpoint, accessKey, secretKey) = (parts[0], parts[1], parts[2]);
        }
        else
        {
            try
            {
                _container = new ContainerBuilder(Image)
                    .WithEnvironment("RUSTFS_ACCESS_KEY", AccessKey)
                    .WithEnvironment("RUSTFS_SECRET_KEY", SecretKey)
                    .WithPortBinding(Port, assignRandomHostPort: true)
                    .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(Port))
                    .Build();
                await _container.StartAsync();
                (endpoint, accessKey, secretKey) = ($"http://{_container.Hostname}:{_container.GetMappedPublicPort(Port)}", AccessKey, SecretKey);
            }
            catch (DockerUnavailableException exception)
            {
                _unavailable = exception.Message;
                return;
            }
        }

        _options = new S3BlobOptions { Endpoint = endpoint, Region = "us-east-1", Bucket = Bucket, AccessKey = accessKey, SecretKey = secretKey, Prefix = "app" };
        await CreateBucketAsync(_options);

        _store = new S3BlobStore(S3BlobStorageProvider.CreateClient(_options), _options, TimeProvider.System);
    }

    /// <summary>A porta abre antes de o servidor aceitar pedidos: tenta criar o bucket por até 30 s.</summary>
    private static async Task CreateBucketAsync(S3BlobOptions options)
    {
        using var admin = S3BlobStorageProvider.CreateClient(options);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await admin.PutBucketAsync(Bucket);
                return;
            }
            catch (AmazonS3Exception exception) when (exception.ErrorCode is "BucketAlreadyOwnedByYou" or "BucketAlreadyExists")
            {
                return;
            }
            catch (Exception) when (attempt < 30)
            {
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }
    }

    public IBlobStore StoreWith(string secretKey)
    {
        var options = Ready().Options;
        var wrong = new S3BlobOptions
        {
            Endpoint = options.Endpoint,
            Region = options.Region,
            Bucket = options.Bucket,
            AccessKey = options.AccessKey,
            SecretKey = secretKey,
            MaxRetries = 0,
        };
        return new S3BlobStore(S3BlobStorageProvider.CreateClient(wrong), wrong, TimeProvider.System);
    }

    public async ValueTask DisposeAsync()
    {
        _store?.Dispose();
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    private (S3BlobStore Store, S3BlobOptions Options) Ready()
    {
        if (_unavailable is not null)
        {
            Assert.Skip($"Sem Docker para o servidor S3: {_unavailable}");
        }

        return (_store!, _options!);
    }
}
