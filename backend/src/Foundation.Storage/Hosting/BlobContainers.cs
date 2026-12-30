using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using Foundation.Storage.Diagnostics;

namespace Foundation.Storage.Hosting;

/// <summary>
/// Monta cada container uma vez, na primeira vez que alguém pede: provedor escolhido na configuração,
/// decorators do app e a telemetria por fora.
/// </summary>
internal sealed class BlobContainers(
    BlobContainerNames names,
    IOptionsMonitor<BlobContainerOptions> options,
    IEnumerable<IBlobStorageProvider> providers,
    IEnumerable<IBlobStoreDecorator> decorators) : IBlobContainers
{
    private readonly ConcurrentDictionary<string, Lazy<BlobContainer>> _built = new(StringComparer.Ordinal);
    private readonly IBlobStorageProvider[] _providers = [.. providers];
    private readonly IBlobStoreDecorator[] _decorators = [.. decorators];

    public BlobContainer Get(string name)
    {
        name = BlobContainerNames.Normalize(name);
        if (!names.Contains(name))
        {
            throw new InvalidOperationException(
                $"O container de arquivos '{name}' não foi configurado. Configurados: {string.Join(", ", names)}. Use AddContainer(\"{name}\").");
        }

        return _built.GetOrAdd(name, key => new Lazy<BlobContainer>(() => Build(key))).Value;
    }

    private BlobContainer Build(string name)
    {
        var providerName = options.Get(name).Provider;
        var provider = _providers.FirstOrDefault(candidate => string.Equals(candidate.Name, providerName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(UnknownProvider(name, providerName, _providers.Select(candidate => candidate.Name)));

        var (store, signer) = provider.Create(name);
        foreach (var decorator in _decorators)
        {
            store = decorator.Decorate(name, store);
        }

        return new BlobContainer(name, provider.Name, new InstrumentedBlobStore(store, name, provider.Name), signer);
    }

    internal static string UnknownProvider(string container, string provider, IEnumerable<string> providers) =>
        $"Storage:Containers:{container}:Provider = '{provider}' não é um provedor registrado. Registrados: {string.Join(", ", providers)}.";
}

/// <summary>Os nomes dos containers configurados (para recusar cedo um nome digitado errado).</summary>
internal sealed class BlobContainerNames : HashSet<string>
{
    public BlobContainerNames()
        : base(StringComparer.Ordinal)
    {
    }

    public static string Normalize(string name) => name.ToLowerInvariant();
}
