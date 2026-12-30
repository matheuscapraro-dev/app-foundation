using System.Text.RegularExpressions;

namespace Foundation.Notes;

/// <summary>
/// Como uma menção é escrita no texto (de uma nota, de um comentário): <c>&lt;@id&gt;</c>, o id da conta da pessoa. Guardar o
/// id, e não o nome, faz a menção sobreviver a uma troca de nome e a dois colegas com o mesmo nome;
/// quem mostra a nota resolve o nome na hora. O formato é contrato com o front: não mudar.
/// </summary>
public static partial class Mentions
{
    /// <summary>Teto de pessoas marcadas numa nota: mais que isso é aviso em massa, não conversa.</summary>
    public const int MaxPerNote = 20;

    public static string Token(Guid userId) => $"<@{userId:D}>";

    /// <summary>Quem o texto marca, sem repetir, na ordem em que aparece.</summary>
    public static IReadOnlyList<Guid> In(string body)
    {
        var found = new List<Guid>();
        foreach (Match match in TokenPattern().Matches(body))
        {
            var userId = Guid.Parse(match.Groups["id"].ValueSpan);
            if (!found.Contains(userId))
            {
                found.Add(userId);
            }
        }

        return found;
    }

    /// <summary>
    /// O texto como uma pessoa lê, em texto puro (num aviso, num e-mail): cada menção vira
    /// <c>@Nome</c>, ou <c>@pessoa removida</c> quando o nome não é achado.
    /// </summary>
    public static string ToPlainText(string body, IReadOnlyDictionary<Guid, string> names) =>
        TokenPattern().Replace(
            body,
            match => "@" + (names.TryGetValue(Guid.Parse(match.Groups["id"].ValueSpan), out var name) ? name : RemovedPerson));

    public const string RemovedPerson = "pessoa removida";

    [GeneratedRegex(@"<@(?<id>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})>", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();
}
