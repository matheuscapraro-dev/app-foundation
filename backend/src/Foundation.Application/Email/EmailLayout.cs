using System.Net;

namespace Foundation.Application.Email;

/// <summary>
/// A casca comum dos e-mails dos apps: HTML simples, com estilo em linha (o que os clientes de e-mail
/// respeitam), largura de leitura e o rodapé discreto. Quem monta o e-mail passa o miolo já escapado
/// (com <see cref="Encode"/>); o que vem de fora nunca entra cru.
/// </summary>
public static class EmailLayout
{
    public static string Encode(string value) => WebUtility.HtmlEncode(value);

    public static string Paragraph(string text) => $"<p>{Encode(text)}</p>";

    public static string Button(string label, string url) => $"""
        <p style="margin:32px 0">
          <a href="{Encode(url)}" style="background:#111827;color:#ffffff;padding:12px 20px;border-radius:6px;text-decoration:none;display:inline-block">{Encode(label)}</a>
        </p>
        """;

    public static string Muted(string text) => $"""<p style="font-size:13px;color:#6b7280">{Encode(text)}</p>""";

    /// <param name="body">O miolo em HTML, já escapado.</param>
    public static string Page(string body) => $"""
        <!doctype html>
        <html lang="pt-BR">
        <body style="margin:0;padding:24px;font-family:system-ui,-apple-system,'Segoe UI',sans-serif;color:#1f2937;line-height:1.5">
          <div style="max-width:520px;margin:0 auto">
            {body}
          </div>
        </body>
        </html>
        """;

    /// <summary>
    /// O e-mail de uma ação só (convite, confirmação, aviso): parágrafos, o botão, o endereço do botão
    /// por extenso (para quem não consegue clicar) e o rodapé. Sai em HTML e em texto.
    /// </summary>
    public static EmailMessage ActionEmail(
        string to,
        string? toName,
        string subject,
        IReadOnlyList<string> paragraphs,
        (string Label, string Url) action,
        string footer)
    {
        ArgumentNullException.ThrowIfNull(paragraphs);
        var text = string.Join("\n\n", [.. paragraphs, $"{action.Label}: {action.Url}", footer]);

        var html = Page(string.Concat(
            string.Concat(paragraphs.Select(Paragraph)),
            Button(action.Label, action.Url),
            Muted("Se o botão não funcionar, copie e cole este endereço no navegador:"),
            Muted(action.Url),
            Muted(footer)));

        return new EmailMessage(to, toName, subject, html, text);
    }
}
