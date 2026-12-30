namespace Foundation.Storage;

/// <summary>As regras dos metadados livres, iguais em todo provedor.</summary>
public static class BlobMetadata
{
    /// <summary>Onde o hash do conteúdo fica guardado; reservado à biblioteca.</summary>
    public const string Sha256Key = "sha256";

    /// <summary>O S3 aceita até 2 KB de metadados do usuário; sobra folga para o hash.</summary>
    public const int MaxTotalBytes = 1800;

    private static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();

    /// <summary>
    /// Confere e normaliza: chaves em minúsculas com letras, dígitos e <c>-</c>; valores ASCII
    /// imprimíveis (vão em cabeçalho HTTP). O app guarda ids e códigos aqui, nunca texto da pessoa.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Normalize(IReadOnlyDictionary<string, string>? metadata)
    {
        if (metadata is null || metadata.Count == 0)
        {
            return Empty;
        }

        var normalized = new Dictionary<string, string>(StringComparer.Ordinal);
        var total = 0;
        foreach (var (rawKey, value) in metadata)
        {
            var key = rawKey.ToLowerInvariant();
            if (key.Length == 0 || key == Sha256Key || !key.All(ch => char.IsAsciiLetterLower(ch) || char.IsAsciiDigit(ch) || ch == '-'))
            {
                throw new ArgumentException($"Chave de metadado inválida ou reservada: '{rawKey}'.", nameof(metadata));
            }

            if (value.Any(ch => ch is < ' ' or > '~'))
            {
                throw new ArgumentException($"O metadado '{rawKey}' precisa ser ASCII imprimível.", nameof(metadata));
            }

            total += key.Length + value.Length;
            normalized[key] = value;
        }

        return total <= MaxTotalBytes
            ? normalized
            : throw new ArgumentException($"Metadados passam de {MaxTotalBytes} bytes.", nameof(metadata));
    }
}
