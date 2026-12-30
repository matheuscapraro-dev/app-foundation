using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Foundation.Storage.InMemory;
using Foundation.Storage.Local;

namespace Foundation.Storage.Hosting;

/// <summary>Disco local: <c>Storage:Containers:{container}:Local:RootPath</c>.</summary>
internal sealed class LocalBlobStorageProvider(
    IOptionsMonitor<LocalBlobOptions> options,
    LocalBlobLinks links,
    TimeProvider timeProvider,
    IHostEnvironment? environment = null) : IBlobStorageProvider
{
    public const string ProviderName = "Local";

    public string Name => ProviderName;

    public (IBlobStore Store, IBlobUrlSigner Signer) Create(string container)
    {
        var root = options.Get(container).RootPath;
        // Relativo: à raiz do app (onde está o appsettings), não ao diretório de onde o processo foi chamado.
        var basePath = environment?.ContentRootPath ?? Directory.GetCurrentDirectory();
        var store = new LocalBlobStore(container, Path.GetFullPath(Path.Combine(basePath, root)), links, timeProvider);
        return (store, store);
    }
}

public sealed class LocalBlobOptions
{
    /// <summary>A pasta do container. Relativa à raiz do app.</summary>
    public string RootPath { get; set; } = Path.Combine(".local", "storage");
}

/// <summary>Memória do processo: para provas, nunca para produção (some quando o processo para).</summary>
internal sealed class InMemoryBlobStorageProvider(TimeProvider timeProvider) : IBlobStorageProvider
{
    public const string ProviderName = "InMemory";

    public string Name => ProviderName;

    public (IBlobStore Store, IBlobUrlSigner Signer) Create(string container)
    {
        var store = new InMemoryBlobStore(timeProvider);
        return (store, store);
    }
}
