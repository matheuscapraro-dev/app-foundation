namespace Foundation.Application.Email;

/// <param name="Html">Corpo em HTML; quem monta é responsável por escapar o que veio de fora.</param>
/// <param name="Text">A mesma mensagem em texto puro, para clientes de e-mail sem HTML.</param>
public sealed record EmailMessage(string ToAddress, string? ToName, string Subject, string Html, string Text);

/// <summary>
/// Envio de e-mail transacional. Roda no processamento de eventos (worker), nunca no meio de uma
/// requisição: falha lança exceção, e a outbox tenta de novo. A implementação vem do
/// Foundation.Email (<c>AddFoundationEmail</c>).
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
