using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Foundation.Storage.Local;

namespace Foundation.Storage.Hosting;

/// <summary>
/// Configura o storage de um app:
/// <code>
/// services.AddFoundationStorage(configuration.GetSection("Storage"))
///     .AddS3()
///     .AddContainer("files", isDefault: true);
/// </code>
/// Cada container lê <c>Storage:Containers:{nome}</c> (provedor e a seção dele) e é injetado por
/// nome (<c>[FromKeyedServices("files")] IBlobStore</c>), por <see cref="IBlobContainers"/> ou, o
/// padrão, sem nome.
/// </summary>
public sealed class StorageBuilder
{
    private readonly List<string> _containers = [];
    private readonly List<Action<string, IConfigurationSection>> _providerBindings = [];

    internal StorageBuilder(IServiceCollection services, IConfigurationSection section)
    {
        Services = services;
        Section = section;
    }

    public IServiceCollection Services { get; }

    /// <summary>A seção <c>Storage</c> inteira.</summary>
    public IConfigurationSection Section { get; }

    /// <summary>
    /// Registra um provedor e o jeito de ler a configuração dele em cada container (a seção
    /// <c>Storage:Containers:{container}:{Name}</c>). Para pacotes de provedor, como o S3.
    /// </summary>
    public StorageBuilder AddProvider<TProvider>(string name, Action<string, IConfigurationSection> bindContainer)
        where TProvider : class, IBlobStorageProvider
    {
        Services.AddSingleton<IBlobStorageProvider, TProvider>();
        Registry<BlobProviderNames>().Add(name);
        _providerBindings.Add(bindContainer);
        foreach (var container in _containers)
        {
            bindContainer(container, ContainerSection(container));
        }

        return this;
    }

    /// <summary>
    /// Um container. O padrão também é injetado sem nome (<c>IBlobStore</c>, <c>IBlobUrlSigner</c>).
    /// A configuração é conferida na partida, com mensagem dizendo o que falta.
    /// </summary>
    public StorageBuilder AddContainer(string name, bool isDefault = false)
    {
        if (!BlobKey.IsValidSegment(name) || name.Contains('.', StringComparison.Ordinal))
        {
            throw new ArgumentException($"Nome de container inválido: '{name}'.", nameof(name));
        }

        // A configuração não diferencia maiúsculas (e o GitHub grava as variáveis em maiúsculas):
        // o nome do container também não, e a forma canônica é minúscula.
        name = BlobContainerNames.Normalize(name);

        if (_containers.Contains(name))
        {
            throw new InvalidOperationException($"O container '{name}' já foi registrado.");
        }

        _containers.Add(name);
        Registry<BlobContainerNames>().Add(name);
        var section = ContainerSection(name);
        Services.AddOptions<BlobContainerOptions>(name).Bind(section).ValidateOnStart();
        foreach (var bind in _providerBindings)
        {
            bind(name, section);
        }

        Services.AddKeyedSingleton<IBlobStore>(name, (provider, _) => provider.GetRequiredService<IBlobContainers>().Get(name).Store);
        Services.AddKeyedSingleton<IBlobUrlSigner>(name, (provider, _) => provider.GetRequiredService<IBlobContainers>().Get(name).Signer);
        if (isDefault)
        {
            Services.AddSingleton<IBlobStore>(provider => provider.GetRequiredService<IBlobContainers>().Get(name).Store);
            Services.AddSingleton<IBlobUrlSigner>(provider => provider.GetRequiredService<IBlobContainers>().Get(name).Signer);
        }

        return this;
    }

    /// <summary>
    /// Registra também os containers que só existem na configuração (<c>Storage:Containers:*</c>),
    /// como um container temporário de migração, sem mudar código.
    /// </summary>
    public StorageBuilder AddConfiguredContainers()
    {
        foreach (var child in Section.GetSection("Containers").GetChildren())
        {
            if (!_containers.Contains(BlobContainerNames.Normalize(child.Key)))
            {
                AddContainer(child.Key);
            }
        }

        return this;
    }

    /// <summary>Embrulha o storage de todos os containers (ver <see cref="IBlobStoreDecorator"/>).</summary>
    public StorageBuilder AddDecorator<TDecorator>()
        where TDecorator : class, IBlobStoreDecorator
    {
        Services.AddSingleton<IBlobStoreDecorator, TDecorator>();
        return this;
    }

    private IConfigurationSection ContainerSection(string name) => Section.GetSection("Containers").GetSection(name);

    private T Registry<T>() =>
        (T)Services.Single(descriptor => descriptor.ServiceType == typeof(T)).ImplementationInstance!;
}

public static class StorageServiceCollectionExtensions
{
    /// <summary>
    /// O storage com os provedores que não precisam de pacote (<c>Local</c> e <c>InMemory</c>) e os
    /// links do disco local (<c>Storage:Local</c>).
    /// </summary>
    public static StorageBuilder AddFoundationStorage(this IServiceCollection services, IConfigurationSection section)
    {
        if (services.Any(descriptor => descriptor.ServiceType == typeof(BlobContainerNames)))
        {
            throw new InvalidOperationException("AddFoundationStorage já foi chamado; use o StorageBuilder que ele devolveu.");
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new BlobContainerNames());
        services.AddSingleton(new BlobProviderNames());
        services.AddSingleton<IBlobContainers, BlobContainers>();
        services.AddSingleton<IValidateOptions<BlobContainerOptions>, BlobContainerOptionsValidator>();
        services.AddOptions<LocalBlobLinkOptions>().Bind(section.GetSection("Local"));
        services.AddSingleton<LocalBlobLinks>();

        return new StorageBuilder(services, section)
            .AddProvider<LocalBlobStorageProvider>(LocalBlobStorageProvider.ProviderName, (container, containerSection) =>
                services.AddOptions<LocalBlobOptions>(container).Bind(containerSection.GetSection(LocalBlobStorageProvider.ProviderName)))
            .AddProvider<InMemoryBlobStorageProvider>(InMemoryBlobStorageProvider.ProviderName, (_, _) => { });
    }
}

/// <summary>
/// Recusa na partida um container com provedor que não existe. Confere pelos nomes, não pelas
/// instâncias: os provedores dependem das próprias opções, que dependem desta conferência.
/// </summary>
internal sealed class BlobContainerOptionsValidator(BlobProviderNames providers) : IValidateOptions<BlobContainerOptions>
{
    public ValidateOptionsResult Validate(string? name, BlobContainerOptions options) =>
        providers.Contains(options.Provider)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(BlobContainers.UnknownProvider(name ?? string.Empty, options.Provider, providers));
}

/// <summary>Os nomes dos provedores registrados.</summary>
internal sealed class BlobProviderNames : HashSet<string>
{
    public BlobProviderNames()
        : base(StringComparer.OrdinalIgnoreCase)
    {
    }
}
