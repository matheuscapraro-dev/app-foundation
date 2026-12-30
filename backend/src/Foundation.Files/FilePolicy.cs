using System.ComponentModel.DataAnnotations;

namespace Foundation.Files;

/// <summary>
/// As regras de um uso de arquivo: quanto pode ter e que tipos aceita. Cada módulo do app declara as
/// suas; quem pode enviar ou ver é decidido pela rota do módulo, que conhece o dono do arquivo. Os usos
/// enviados pela tela são registrados (<see cref="FilesDependencyInjection.AddFilePolicy"/>): a limpeza
/// apaga o arquivo desses usos que chegou e ficou sem uso.
/// </summary>
/// <param name="Purpose">O nome do uso (<c>task.attachment</c>), gravado no arquivo e usado no storage. Nunca renomear.</param>
public sealed record FilePolicy(string Purpose, long MaxBytes, IReadOnlyList<FileType> Accepts)
{
    /// <summary>Os tipos aceitos, para mensagem de erro e para a tela ("PDF, DOCX, PNG...").</summary>
    public string AcceptedLabels => string.Join(", ", Accepts.Select(type => type.Label));

    public FileType? Accept(string fileName, string? declaredContentType) =>
        FileTypes.Resolve(fileName, declaredContentType) is { } type && Accepts.Contains(type) ? type : null;
}

/// <summary>Os usos enviados pela tela, registrados pelo app (e pelos pacotes que anexam arquivos, como as notas).</summary>
public interface IFilePolicies
{
    IReadOnlyCollection<FilePolicy> All { get; }

    /// <summary>O uso registrado com este nome, ou nulo.</summary>
    FilePolicy? Find(string purpose);
}

internal sealed class FilePolicyRegistry : IFilePolicies
{
    private readonly Dictionary<string, FilePolicy> _byPurpose = new(StringComparer.Ordinal);

    public FilePolicyRegistry(IEnumerable<FilePolicy> policies)
    {
        foreach (var policy in policies)
        {
            if (policy.Purpose.Length is 0 or > StoredFile.MaxPurposeLength)
            {
                throw new InvalidOperationException($"O uso de arquivo '{policy.Purpose}' tem nome vazio ou longo demais.");
            }

            if (_byPurpose.TryGetValue(policy.Purpose, out var existing) && existing != policy)
            {
                throw new InvalidOperationException($"O uso de arquivo '{policy.Purpose}' foi registrado duas vezes com regras diferentes.");
            }

            _byPurpose[policy.Purpose] = policy;
        }
    }

    public IReadOnlyCollection<FilePolicy> All => _byPurpose.Values;

    public FilePolicy? Find(string purpose) => _byPurpose.GetValueOrDefault(purpose);
}

public sealed class FilesOptions
{
    public const string SectionName = "Files";

    /// <summary>Quanto cada empresa pode guardar em arquivos.</summary>
    [Range(1L, long.MaxValue)]
    public long QuotaBytes { get; init; } = 5L * 1024 * 1024 * 1024;

    /// <summary>Validade do link de envio (o navegador começa o PUT dentro dele).</summary>
    [Range(typeof(TimeSpan), "00:01:00", "01:00:00")]
    public TimeSpan UploadLinkLifetime { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Validade do link de download.</summary>
    [Range(typeof(TimeSpan), "00:00:30", "01:00:00")]
    public TimeSpan DownloadLinkLifetime { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Quanto um envio pode ficar sem confirmação antes de a limpeza apagá-lo.</summary>
    [Range(typeof(TimeSpan), "00:05:00", "7.00:00:00")]
    public TimeSpan PendingLifetime { get; init; } = TimeSpan.FromHours(2);

    /// <summary>
    /// Quanto um arquivo enviado pela tela pode esperar o registro que vai usá-lo (o campo de escrever
    /// pode ficar aberto um bom tempo antes de a pessoa salvar). Depois, sem uso, a limpeza apaga.
    /// </summary>
    [Range(typeof(TimeSpan), "00:10:00", "30.00:00:00")]
    public TimeSpan UnusedLifetime { get; init; } = TimeSpan.FromDays(1);
}
