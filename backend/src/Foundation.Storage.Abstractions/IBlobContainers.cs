namespace Foundation.Storage;

/// <summary>
/// Os containers configurados no app, pelo nome (ex.: <c>files</c>, <c>backups</c>). Cada um tem
/// o seu provedor, bucket e credencial; o código só conhece o nome.
/// </summary>
public interface IBlobContainers
{
    /// <summary>O container; nome que não foi configurado é erro de programação e lança exceção.</summary>
    BlobContainer Get(string name);
}

/// <summary>Um container: o storage e quem assina links para ele.</summary>
/// <param name="Provider">O nome do provedor (<c>S3</c>, <c>Local</c>, <c>InMemory</c>), para métricas e diagnóstico.</param>
public sealed record BlobContainer(string Name, string Provider, IBlobStore Store, IBlobUrlSigner Signer);

/// <summary>Um item da listagem: o que todo provedor devolve sem um pedido por arquivo.</summary>
public sealed record BlobListItem(BlobKey Key, long Size, DateTimeOffset LastModified, string? ETag);
