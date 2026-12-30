using System.Text;

namespace Foundation.Storage;

/// <summary>
/// Monta o cabeçalho <c>Content-Disposition</c> com o nome do arquivo seguro para HTTP: uma versão
/// ASCII em <c>filename</c> para navegador antigo e o nome real (acentos inclusos) em
/// <c>filename*</c> (RFC 6266/5987).
/// </summary>
public static class ContentDisposition
{
    public static string Attachment(string? fileName) => Build("attachment", fileName);

    public static string Inline(string? fileName) => Build("inline", fileName);

    private static string Build(string type, string? fileName)
    {
        var name = Clean(fileName);
        if (name.Length == 0)
        {
            return type;
        }

        var ascii = new StringBuilder(name.Length);
        foreach (var ch in name.Normalize(NormalizationForm.FormD))
        {
            if (ch < 128 && !char.IsControl(ch) && ch is not ('"' or '\\'))
            {
                ascii.Append(ch);
            }
            else if (char.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                ascii.Append('_');
            }
        }

        return $"{type}; filename=\"{ascii}\"; filename*=UTF-8''{Uri.EscapeDataString(name)}";
    }

    /// <summary>Só o nome (sem pasta), sem controle, aspas nem barras, com no máximo 200 caracteres.</summary>
    public static string Clean(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return string.Empty;
        }

        var name = fileName.Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..];
        var cleaned = string.Concat(name.Where(ch => !char.IsControl(ch) && ch is not ('"' or '/'))).Trim();
        return cleaned.Length <= 200 ? cleaned : cleaned[..200];
    }
}
