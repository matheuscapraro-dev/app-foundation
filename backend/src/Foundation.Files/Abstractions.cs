using Microsoft.EntityFrameworkCore;
using Foundation.Storage;

namespace Foundation.Files;

/// <summary>
/// O que os arquivos leem e gravam no banco do app. O contexto do app implementa (a tabela entra no
/// modelo com <see cref="FilesModelBuilderExtensions.AddFoundationFiles"/>). Os arquivos são da empresa
/// (filtro automático).
/// </summary>
public interface IFilesDbContext
{
    DbSet<StoredFile> StoredFiles { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Onde um arquivo novo vai morar no storage.</summary>
/// <param name="FileName">O nome já limpo, com a extensão do tipo.</param>
/// <param name="Destination">
/// O que o módulo dono passou a <see cref="FileUploads.ReserveAsync"/> (a pasta do registro, por exemplo);
/// nulo quando não passou nada. Só o layout do app sabe ler.
/// </param>
public sealed record FileKeyRequest(Guid TenantId, Guid FileId, FilePolicy Policy, string FileName, object? Destination);

/// <summary>
/// Monta a chave de cada arquivo no storage. O padrão (<see cref="FlatFileKeyLayout"/>) separa por empresa
/// e uso; o app troca por um que siga as pastas dele. A chave nunca leva o texto da pessoa sem limpar.
/// </summary>
public interface IFileKeyLayout
{
    ValueTask<BlobKey> KeyForAsync(FileKeyRequest request, CancellationToken cancellationToken);
}

/// <summary><c>&lt;empresa&gt;/&lt;uso&gt;/&lt;nome-legível&gt;-&lt;id&gt;.&lt;ext&gt;</c>.</summary>
public sealed class FlatFileKeyLayout : IFileKeyLayout
{
    public ValueTask<BlobKey> KeyForAsync(FileKeyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValueTask.FromResult(BlobKey.Join(
            request.TenantId.ToString("N"),
            StorageNames.Slug(request.Policy.Purpose),
            StorageNames.File(request.FileName, request.FileId)));
    }
}

/// <summary>
/// Quem usa arquivos: os ids dos arquivos ligados a algo (os anexos das notas, os de uma tarefa). A
/// limpeza só apaga o arquivo enviado pela tela que nenhum uso registrado
/// (<see cref="FilesDependencyInjection.AddStoredFileUsage{TUsage}"/>) devolve. A consulta é do mesmo
/// contexto do app e ignora o filtro de empresa (a limpeza passa por todas).
/// </summary>
public interface IStoredFileUsage
{
    IQueryable<Guid> UsedFileIds();
}
