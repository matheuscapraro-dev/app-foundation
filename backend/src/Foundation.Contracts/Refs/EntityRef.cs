using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Foundation.Contracts.Refs;

/// <summary>
/// Um registro de qualquer app, citado por outro: <c>&lt;app&gt;/&lt;tipo&gt;/&lt;id&gt;</c>
/// (<c>sample/deal/0192...</c>). Única dentro da empresa; a empresa vai à parte (a organização).
/// É o mesmo formato do campo <c>ref</c> dos contratos de <c>foundation.refs</c>.
/// </summary>
public readonly partial record struct EntityRef
{
    public const int MaxLength = 32 + 1 + 64 + 1 + 128;

    private EntityRef(string app, string type, string id)
    {
        App = app;
        Type = type;
        Id = id;
    }

    /// <summary>O app dono do registro (<c>sample</c>).</summary>
    public string App { get; }

    /// <summary>O tipo do registro no app dono (<c>deal</c>).</summary>
    public string Type { get; }

    /// <summary>O id do registro no app dono.</summary>
    public string Id { get; }

    /// <exception cref="ArgumentException">Uma das partes fora do formato.</exception>
    public static EntityRef Create(string app, string type, string id)
    {
        var text = $"{app}/{type}/{id}";
        return TryParse(text, out var reference)
            ? reference
            : throw new ArgumentException($"Referência fora do formato <app>/<tipo>/<id>: '{text}'.", nameof(id));
    }

    public static EntityRef Create(string app, string type, Guid id) => Create(app, type, id.ToString());

    /// <exception cref="FormatException">O texto não é uma referência.</exception>
    public static EntityRef Parse(string text) =>
        TryParse(text, out var reference) ? reference : throw new FormatException("Referência fora do formato <app>/<tipo>/<id>.");

    public static bool TryParse([NotNullWhen(true)] string? text, out EntityRef reference)
    {
        reference = default;
        if (text is null || text.Length > MaxLength)
        {
            return false;
        }

        var match = Pattern().Match(text);
        if (!match.Success)
        {
            return false;
        }

        reference = new EntityRef(match.Groups["app"].Value, match.Groups["type"].Value, match.Groups["id"].Value);
        return true;
    }

    public override string ToString() => $"{App}/{Type}/{Id}";

    [GeneratedRegex("^(?<app>[a-z][a-z0-9-]{0,31})/(?<type>[a-z][a-z0-9-]{0,63})/(?<id>[A-Za-z0-9_-]{1,128})$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
