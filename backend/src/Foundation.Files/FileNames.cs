using System.Globalization;
using System.Text;
using Foundation.Storage;

namespace Foundation.Files;

/// <summary>O nome com que um arquivo aparece e é baixado.</summary>
public static class FileNames
{
    /// <summary>
    /// O nome novo de um arquivo guardado: limpo, com a extensão do tipo que os bytes confirmaram (um
    /// PDF continua ".pdf"). Sem tipo conhecido (saiu da lista), fica a extensão atual.
    /// </summary>
    public static string Rename(StoredFile file, string fileName) =>
        FileTypes.Resolve(file.FileName, file.ContentType) is { } type
            ? Clean(fileName, type)
            : KeepExtension(ContentDisposition.Clean(fileName), Path.GetExtension(file.FileName));

    private static string KeepExtension(string name, string extension) =>
        name.Length == 0 || name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? name : name + extension;

    /// <summary>Sem pasta nem caracteres de controle, com a extensão do tipo se faltar, no tamanho que cabe.</summary>
    public static string Clean(string fileName, FileType type)
    {
        var name = ContentDisposition.Clean(fileName);
        if (name.Length == 0)
        {
            name = "arquivo";
        }

        if (!type.Extensions.Contains(Path.GetExtension(name).ToLowerInvariant()))
        {
            name += type.Extensions[0];
        }

        return name.Length <= StoredFile.MaxFileNameLength ? name : name[^StoredFile.MaxFileNameLength..];
    }
}

/// <summary>
/// Os nomes no storage, para quem abre o bucket entender o que é cada coisa: o nome legível com o id
/// no final (o nome orienta, o id garante que é único e que não muda). Só letras sem acento, números
/// e hífen: o que a pessoa digitou nunca vira caminho.
/// </summary>
public static class StorageNames
{
    private const int MaxSlugLength = 60;

    /// <summary>"Proposta Comercial (v2).pdf" → "proposta-comercial-v2"; vazio vira "sem-nome".</summary>
    public static string Slug(string? text)
    {
        var builder = new StringBuilder();
        foreach (var character in (text ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var lower = char.ToLowerInvariant(character);
            if (char.IsAsciiLetterOrDigit(lower))
            {
                builder.Append(lower);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var slug = builder.ToString().Trim('-');
        if (slug.Length > MaxSlugLength)
        {
            slug = slug[..MaxSlugLength].TrimEnd('-');
        }

        return slug.Length == 0 ? "sem-nome" : slug;
    }

    /// <summary>Uma pasta: "obra-centro-3-andares-01a118cb77687...".</summary>
    public static string Folder(string? name, Guid id) => $"{Slug(name)}-{id:N}";

    /// <summary>Um arquivo: "proposta-comercial-01a1232e....pdf" (a extensão só se for simples).</summary>
    public static string File(string? fileName, Guid id)
    {
        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (extension.Length > 10 || extension.Skip(1).Any(character => !char.IsAsciiLetterOrDigit(character)))
        {
            extension = string.Empty;
        }

        return $"{Slug(Path.GetFileNameWithoutExtension(fileName))}-{id:N}{extension}";
    }
}
