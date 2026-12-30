using System.Text;

namespace Foundation.Application;

/// <summary>
/// A comparação de texto das buscas de lista: sem diferenciar maiúscula nem acento ("orcamento" acha
/// "Orçamento", e "orçamento" acha "Orcamento"). Vale igual em memória e na consulta: o
/// <c>PlatformDbContext</c> a traduz para o Postgres, sem extensão e sem migration. O que a pessoa digita é
/// sempre literal (% e _ são letras). Para procurar em textos longos, use o índice de busca
/// (<c>Foundation.Search</c>).
/// </summary>
public static class TextSearch
{
    /// <summary>As letras com acento, maiúsculas inclusive: o <c>lower</c> do banco depende do idioma dele.</summary>
    public const string AccentsFrom = "áàâãäéèêëíìîïóòôõöúùûüçñÁÀÂÃÄÉÈÊËÍÌÎÏÓÒÔÕÖÚÙÛÜÇÑ";

    /// <summary>A letra sem acento de cada uma de <see cref="AccentsFrom"/>, na mesma posição.</summary>
    public const string AccentsTo = "aaaaaeeeeiiiiooooouuuucnaaaaaeeeeiiiiooooouuuucn";

    /// <summary><paramref name="text"/> contém <paramref name="search"/>? Texto nulo não contém nada.</summary>
    public static bool Contains(string? text, string search)
    {
        ArgumentNullException.ThrowIfNull(search);
        return text is not null && Fold(text).Contains(Fold(search), StringComparison.Ordinal);
    }

    /// <summary>Em minúsculas e sem acento, sem mudar o tamanho do texto.</summary>
    public static string Fold(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var folded = new StringBuilder(text.Length);
        foreach (var letter in text)
        {
            var accent = letter < 128 ? -1 : AccentsFrom.IndexOf(letter, StringComparison.Ordinal);
            folded.Append(accent >= 0 ? AccentsTo[accent] : char.ToLowerInvariant(letter));
        }

        return folded.ToString();
    }
}
