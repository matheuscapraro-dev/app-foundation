namespace Foundation.Storage.Hosting;

/// <summary>
/// Um jeito de guardar arquivos (disco, memória, S3...). Cada container escolhe o seu pelo nome
/// (<c>Storage:Containers:{container}:Provider</c>); somar um provedor é registrar mais um destes,
/// sem mexer em quem usa os containers.
/// </summary>
public interface IBlobStorageProvider
{
    /// <summary>O nome na configuração (ex.: <c>S3</c>).</summary>
    string Name { get; }

    /// <summary>O storage e o assinador do container, já com a configuração dele.</summary>
    (IBlobStore Store, IBlobUrlSigner Signer) Create(string container);
}

/// <summary>
/// Embrulha o storage de um container (Decorator): criptografia, cache, injeção de falhas nas
/// provas. A telemetria é sempre a camada de fora.
/// </summary>
public interface IBlobStoreDecorator
{
    IBlobStore Decorate(string container, IBlobStore store);
}

/// <summary>A escolha de provedor de um container.</summary>
public sealed class BlobContainerOptions
{
    public string Provider { get; set; } = "Local";
}
