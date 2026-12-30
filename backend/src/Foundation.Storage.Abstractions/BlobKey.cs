using System.Text;

namespace Foundation.Storage;

/// <summary>
/// O endereço de um arquivo dentro de um container: segmentos separados por <c>/</c>, sem começar
/// nem terminar em barra, sem <c>.</c>/<c>..</c> e só com caracteres seguros em qualquer provedor.
/// Quem monta a chave é o app, nunca o texto da pessoa: o nome original do arquivo vai em metadado.
/// </summary>
public readonly record struct BlobKey
{
    /// <summary>O limite do S3 e do R2, em bytes UTF-8.</summary>
    public const int MaxLength = 1024;

    private readonly string? _value;

    private BlobKey(string value) => _value = value;

    public string Value => _value ?? throw new InvalidOperationException("Chave de arquivo não inicializada.");

    /// <summary>Monta a chave e recusa o que não serve (ver <see cref="TryParse"/>).</summary>
    public static BlobKey From(string value) =>
        TryParse(value, out var key) ? key : throw new ArgumentException($"Chave de arquivo inválida: '{value}'.", nameof(value));

    /// <summary>Junta segmentos com <c>/</c>; cada um passa pela mesma conferência.</summary>
    public static BlobKey Join(params ReadOnlySpan<string> segments) => From(string.Join('/', segments.ToArray()));

    public static bool TryParse(string? value, out BlobKey key)
    {
        key = default;
        if (string.IsNullOrEmpty(value) || Encoding.UTF8.GetByteCount(value) > MaxLength)
        {
            return false;
        }

        foreach (var segment in value.Split('/'))
        {
            if (!IsValidSegment(segment))
            {
                return false;
            }
        }

        key = new BlobKey(value);
        return true;
    }

    /// <summary>O prefixo que contém a chave até o último segmento (ex.: <c>a/b/c.pdf</c> → <c>a/b/</c>).</summary>
    public BlobPrefix Parent =>
        Value.LastIndexOf('/') is var index and > 0 ? BlobPrefix.From(Value[..(index + 1)]) : BlobPrefix.Root;

    public bool IsUnder(BlobPrefix prefix) => Value.StartsWith(prefix.Value, StringComparison.Ordinal);

    public override string ToString() => Value;

    /// <summary>
    /// Letras, dígitos ASCII e <c>- _ . = +</c>, sem começar com ponto. Nada de espaço, acento, barra
    /// invertida ou caractere de controle: o mesmo texto vira caminho no disco, URL assinada e
    /// cabeçalho HTTP sem escapes. Ponto no começo fica reservado (arquivos ocultos, <c>..</c>).
    /// </summary>
    public static bool IsValidSegment(string segment)
    {
        if (segment.Length == 0 || segment[0] == '.')
        {
            return false;
        }

        foreach (var ch in segment)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_' or '.' or '=' or '+'))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// Um prefixo de chaves, sempre terminado em <c>/</c>: apagar <c>tenant/1/</c> nunca pega
/// <c>tenant/10/</c>. <see cref="Root"/> é o container inteiro.
/// </summary>
public readonly record struct BlobPrefix
{
    private readonly string? _value;

    private BlobPrefix(string value) => _value = value;

    public static BlobPrefix Root => new(string.Empty);

    public string Value => _value ?? string.Empty;

    public bool IsRoot => Value.Length == 0;

    public static BlobPrefix From(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return Root;
        }

        if (!value.EndsWith('/') || !BlobKey.TryParse(value[..^1], out _))
        {
            throw new ArgumentException($"Prefixo inválido: '{value}'. Precisa terminar em '/' e ter só segmentos válidos.", nameof(value));
        }

        return new BlobPrefix(value);
    }

    public static BlobPrefix Join(params ReadOnlySpan<string> segments) => From(string.Join('/', segments.ToArray()) + "/");

    /// <summary>Uma chave dentro deste prefixo.</summary>
    public BlobKey Combine(string relative) => BlobKey.From(Value + relative);

    public override string ToString() => Value;
}
