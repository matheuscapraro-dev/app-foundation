using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Foundation.Storage.AspNetCore;
using Foundation.Storage.Hosting;

namespace Foundation.Storage.Tests;

/// <summary>
/// Os links do disco local, atendidos pelo endpoint de verdade: o app usa o mesmo fluxo de upload e
/// download direto que usaria com o R2.
/// </summary>
public sealed class LocalLinkTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"foundation-links-{Guid.NewGuid():N}");
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private WebApplication? _app;
    private HttpClient? _http;

    private IBlobContainers Containers => _app!.Services.GetRequiredService<IBlobContainers>();

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Storage:Local:BasePath"] = "/files/blobs",
            ["Storage:Containers:files:Provider"] = "Local",
            ["Storage:Containers:files:Local:RootPath"] = _root,
        });
        builder.Services.AddSingleton<TimeProvider>(_time);
        builder.Services.AddFoundationStorage(builder.Configuration.GetSection("Storage")).AddContainer("files", isDefault: true);
        _app = builder.Build();
        _app.MapLocalBlobEndpoints("/files/blobs");
        await _app.StartAsync(Ct);
        _http = _app.GetTestClient();
    }

    [Fact]
    public async Task The_browser_uploads_and_downloads_through_signed_links()
    {
        var key = BlobKey.From("deals/1/proposta.pdf");
        var signer = Containers.Get("files").Signer;

        var upload = await signer.SignUploadAsync(key, new UploadOptions(TimeSpan.FromMinutes(10), "application/pdf"), Ct);
        Assert.Equal("PUT", upload.Method);
        Assert.False(upload.Url.IsAbsoluteUri);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(upload.Url, "%PDF-1.7", upload.Headers["Content-Type"])).StatusCode);

        var download = await signer.SignDownloadAsync(key, new DownloadOptions(TimeSpan.FromMinutes(5), "Proposta comercial.pdf"), Ct);
        var get = await _http!.GetAsync(download.Url, Ct);

        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("application/pdf", get.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Proposta comercial.pdf", get.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal("%PDF-1.7"u8.ToArray(), await get.Content.ReadAsByteArrayAsync(Ct));
    }

    [Fact]
    public async Task An_upload_with_another_content_type_is_refused()
    {
        var upload = await Containers.Get("files").Signer.SignUploadAsync(BlobKey.From("x/a.pdf"), new UploadOptions(TimeSpan.FromMinutes(10), "application/pdf"), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(upload.Url, "<script>", "text/html")).StatusCode);
        Assert.Null(await Containers.Get("files").Store.GetInfoAsync(BlobKey.From("x/a.pdf"), Ct));
    }

    [Fact]
    public async Task An_expired_or_tampered_link_does_not_work()
    {
        var signer = Containers.Get("files").Signer;
        var key = BlobKey.From("x/b.txt");
        await Containers.Get("files").Store.PutAsync(key, new MemoryStream("segredo"u8.ToArray()), new BlobWriteOptions("text/plain"), Ct);

        var download = await signer.SignDownloadAsync(key, new DownloadOptions(TimeSpan.FromMinutes(5)), Ct);
        var tampered = new Uri(download.Url.OriginalString[..^3] + "abc", UriKind.Relative);
        Assert.Equal(HttpStatusCode.NotFound, (await _http!.GetAsync(tampered, Ct)).StatusCode);

        // Um link de download não serve para gravar.
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(download.Url, "outra coisa", "text/plain")).StatusCode);

        _time.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync(download.Url, Ct)).StatusCode);
    }

    public async ValueTask DisposeAsync()
    {
        _http?.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }

        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private async Task<HttpResponseMessage> PutAsync(Uri url, string body, string contentType)
    {
        using var content = new StringContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return await _http!.PutAsync(url, content, Ct);
    }
}
