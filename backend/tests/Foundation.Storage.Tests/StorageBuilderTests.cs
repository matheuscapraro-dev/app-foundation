using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Foundation.Storage.Hosting;
using Foundation.Storage.S3;

namespace Foundation.Storage.Tests;

/// <summary>O registro no DI: containers por nome, provedor escolhido pela configuração, erros na partida.</summary>
public sealed class StorageBuilderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_container_uses_its_provider_and_is_injected_by_name_or_as_default()
    {
        using var services = Build(new()
        {
            ["Storage:Containers:files:Provider"] = "InMemory",
            ["Storage:Containers:backups:Provider"] = "InMemory",
        }, builder => builder.AddContainer("files", isDefault: true).AddContainer("backups"));

        var files = services.GetRequiredKeyedService<IBlobStore>("files");
        await files.PutAsync(BlobKey.From("a.txt"), new MemoryStream("x"u8.ToArray()), new BlobWriteOptions("text/plain"), Ct);

        Assert.Same(files, services.GetRequiredService<IBlobStore>());
        Assert.Null(await services.GetRequiredKeyedService<IBlobStore>("backups").GetInfoAsync(BlobKey.From("a.txt"), Ct));
        Assert.Equal("InMemory", services.GetRequiredService<IBlobContainers>().Get("backups").Provider);
    }

    [Fact]
    public void A_container_that_was_not_configured_is_a_clear_error()
    {
        using var services = Build(new() { ["Storage:Containers:files:Provider"] = "InMemory" }, builder => builder.AddContainer("files"));

        var error = Assert.Throws<InvalidOperationException>(() => services.GetRequiredService<IBlobContainers>().Get("fotos"));
        Assert.Contains("AddContainer(\"fotos\")", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_provider_fails_at_startup()
    {
        using var services = Build(new() { ["Storage:Containers:files:Provider"] = "Dropbox" }, builder => builder.AddContainer("files"));

        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptionsMonitor<BlobContainerOptions>>().Get("files"));
        Assert.Contains("Dropbox", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void S3_without_credentials_fails_at_startup_saying_what_is_missing()
    {
        using var services = Build(
            new()
            {
                ["Storage:Containers:files:Provider"] = "S3",
                ["Storage:Containers:files:S3:Endpoint"] = "https://conta.r2.cloudflarestorage.com/sales-flow",
                ["Storage:Containers:files:S3:Bucket"] = "sales-flow",
            },
            builder => builder.AddS3().AddContainer("files"));

        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptionsMonitor<S3BlobOptions>>().Get("files"));
        Assert.Contains("Storage:Containers:files:S3:AccessKey", error.Message, StringComparison.Ordinal);
        Assert.Contains("sem o bucket no caminho", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Containers_on_other_providers_do_not_need_the_s3_section()
    {
        using var services = Build(new() { ["Storage:Containers:files:Provider"] = "InMemory" }, builder => builder.AddS3().AddContainer("files"));

        Assert.NotNull(services.GetRequiredService<IOptionsMonitor<S3BlobOptions>>().Get("files"));
    }

    [Fact]
    public void Containers_declared_only_in_configuration_can_be_registered_too()
    {
        using var services = Build(
            new()
            {
                ["Storage:Containers:files:Provider"] = "InMemory",
                // Como chega das variáveis do GitHub, em maiúsculas.
                ["STORAGE:CONTAINERS:LEGACY:PROVIDER"] = "InMemory",
            },
            builder => builder.AddContainer("files", isDefault: true).AddConfiguredContainers());

        Assert.Equal("legacy", services.GetRequiredService<IBlobContainers>().Get("legacy").Name);
        Assert.Equal("InMemory", services.GetRequiredService<IBlobContainers>().Get("Legacy").Provider);
        Assert.NotNull(services.GetRequiredKeyedService<IBlobStore>("legacy"));
    }

    [Fact]
    public async Task Decorators_wrap_every_container()
    {
        using var services = Build(
            new() { ["Storage:Containers:files:Provider"] = "InMemory" },
            builder => builder.AddContainer("files").AddDecorator<ReadOnlyDecorator>());

        var store = services.GetRequiredKeyedService<IBlobStore>("files");

        await Assert.ThrowsAsync<BlobStoreException>(() =>
            store.PutAsync(BlobKey.From("a.txt"), new MemoryStream(), new BlobWriteOptions("text/plain"), Ct));
    }

    private static ServiceProvider Build(Dictionary<string, string?> settings, Action<StorageBuilder> configure)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new FakeEnvironment());
        configure(services.AddFoundationStorage(configuration.GetSection("Storage")));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    private sealed class ReadOnlyDecorator : IBlobStoreDecorator
    {
        public IBlobStore Decorate(string container, IBlobStore store) => new ReadOnly(store);

        private sealed class ReadOnly(IBlobStore inner) : IBlobStore
        {
            public Task<BlobInfo> PutAsync(BlobKey key, Stream content, BlobWriteOptions options, CancellationToken cancellationToken) =>
                throw new BlobStoreException(BlobErrorKind.Rejected, "Somente leitura.");

            public Task<BlobContent?> OpenReadAsync(BlobKey key, ByteRange? range, CancellationToken cancellationToken) => inner.OpenReadAsync(key, range, cancellationToken);

            public Task<BlobInfo?> GetInfoAsync(BlobKey key, CancellationToken cancellationToken) => inner.GetInfoAsync(key, cancellationToken);

            public Task DeleteAsync(BlobKey key, CancellationToken cancellationToken) => inner.DeleteAsync(key, cancellationToken);

            public Task<BlobInfo?> CopyAsync(BlobKey from, BlobKey to, CancellationToken cancellationToken) => inner.CopyAsync(from, to, cancellationToken);

            public Task<int> DeletePrefixAsync(BlobPrefix prefix, CancellationToken cancellationToken) => inner.DeletePrefixAsync(prefix, cancellationToken);

            public IAsyncEnumerable<BlobListItem> ListAsync(BlobPrefix prefix, CancellationToken cancellationToken) => inner.ListAsync(prefix, cancellationToken);
        }
    }

    private sealed class FakeEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";

        public string ApplicationName { get; set; } = "Tests";

        public string ContentRootPath { get; set; } = Path.GetTempPath();

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
