using System.ComponentModel.DataAnnotations;

namespace Foundation.Application;

/// <summary>
/// Onde o front do app mora e como o produto se chama (seção <c>App</c>): usado nos links e nos textos
/// dos e-mails. A parte web da identidade lê o mesmo <c>App:BaseUrl</c> para voltar ao front.
/// </summary>
public sealed class AppOptions
{
    public const string SectionName = "App";

    /// <summary>Endereço público do front, sem barra no fim. Ex.: <c>https://app.suaempresa.com</c>.</summary>
    [Required]
    [Url]
    public string BaseUrl { get; init; } = "http://localhost:5173";

    /// <summary>Nome do produto nos e-mails (no front, o nome vem da marca do próprio front).</summary>
    [Required]
    public string ProductName { get; init; } = "Foundation";

    /// <summary>Link para uma tela do front, com o token já escapado.</summary>
    public string LinkTo(string path, string? token = null)
    {
        var url = $"{BaseUrl.TrimEnd('/')}{path}";
        return token is null ? url : $"{url}?token={Uri.EscapeDataString(token)}";
    }
}
