using System.Globalization;
using System.Text;

namespace Foundation.Search;

/// <summary>O que foi digitado vira termos de busca, e o texto achado vira um trecho em volta deles.</summary>
internal static class SearchTerms
{
    private const int SnippetLength = 280;

    /// <summary>Palavras que não dizem o assunto e, como prefixo, casariam com quase tudo.</summary>
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "para", "com", "que", "uma", "uns", "umas", "por", "nos", "nas", "dos", "das", "aos", "foi", "mas", "como", "mais",
        "qual", "quais", "quem", "quando", "onde", "eles", "elas", "ele", "ela", "sobre", "este", "esta", "isso", "isto",
        "pelo", "pela", "seu", "sua", "seus", "suas", "tem", "ter", "vai", "vao", "sao", "esse", "essa", "melhor", "the",
    };

    /// <summary>As palavras da busca, sem acento e só letras e números (vão para o <c>to_tsquery</c>, que tem sintaxe própria).</summary>
    public static IReadOnlyList<string> Of(string query)
    {
        var terms = new List<string>();
        var current = new StringBuilder();
        foreach (var character in query + " ")
        {
            if (char.IsLetterOrDigit(character))
            {
                // Os mesmos acentos que a coluna calculada tira.
                var lower = char.ToLowerInvariant(character);
                var accent = SearchModelBuilderExtensions.AccentsFrom.IndexOf(lower, StringComparison.Ordinal);
                current.Append(accent >= 0 ? SearchModelBuilderExtensions.AccentsTo[accent] : lower);
                continue;
            }

            if (current.Length >= 2)
            {
                terms.Add(current.ToString());
            }

            current.Clear();
        }

        return [.. terms.Where(term => term.Length >= 3 && !StopWords.Contains(term)).Distinct(StringComparer.Ordinal).Take(20)];
    }

    /// <summary>
    /// Um radical aproximado, para a busca por prefixo: tira as duas últimas letras das palavras maiores
    /// (plural, gênero, flexão do verbo), sem ficar com menos de quatro. "orcamentos" vira <c>orcament</c>,
    /// "filial" vira <c>fili</c> e acha "filiais".
    /// </summary>
    public static string Stem(string term) => term.Length <= 4 ? term : term[..Math.Max(4, term.Length - 2)];

    /// <summary>A expressão do <c>to_tsquery</c>: qualquer termo casa (OU), cada um pelo radical.</summary>
    public static string Expression(IReadOnlyList<string> terms) => string.Join(" | ", terms.Select(term => Stem(term) + ":*"));

    /// <summary>Um pedaço do texto em volta do primeiro termo achado (sem acento na comparação), ou o começo.</summary>
    public static string Snippet(string body, IReadOnlyList<string> terms)
    {
        if (body.Length <= SnippetLength)
        {
            return body;
        }

        var folded = Fold(body);
        var hit = terms
            .Select(term => folded.IndexOf(Fold(term.Length > 5 ? term[..5] : term), StringComparison.Ordinal))
            .Where(index => index >= 0)
            .DefaultIfEmpty(0)
            .Min();
        var start = Math.Max(0, hit - (SnippetLength / 3));
        var length = Math.Min(SnippetLength, body.Length - start);
        return (start > 0 ? "…" : string.Empty) + body.Substring(start, length).Trim() + (start + length < body.Length ? "…" : string.Empty);
    }

    /// <summary>Tira acento sem mudar o tamanho do texto: as posições continuam valendo no original.</summary>
    public static string Fold(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            // Emoji é um par de surrogates: metade sozinha não normaliza (Normalize lança), e não tem acento.
            if (character < 128 || char.IsSurrogate(character))
            {
                builder.Append(char.ToLowerInvariant(character));
                continue;
            }

            var decomposed = character.ToString().Normalize(NormalizationForm.FormD);
            var letter = decomposed.FirstOrDefault(part => CharUnicodeInfo.GetUnicodeCategory(part) != UnicodeCategory.NonSpacingMark);
            builder.Append(char.ToLowerInvariant(letter == '\0' ? character : letter));
        }

        return builder.ToString();
    }
}
