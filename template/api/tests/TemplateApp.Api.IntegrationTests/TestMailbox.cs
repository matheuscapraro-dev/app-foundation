using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Foundation.Application.Email;

namespace TemplateApp.Api.IntegrationTests;

/// <summary>
/// Caixa de entrada de mentira: guarda tudo o que a API (ou o worker) "enviou". Os e-mails saem pela
/// outbox, em segundo plano, então ler é esperar até chegar.
/// </summary>
public sealed partial class TestMailbox : IEmailSender
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly ConcurrentQueue<EmailMessage> _messages = new();

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        _messages.Enqueue(message);
        return Task.CompletedTask;
    }

    /// <summary>Espera chegar um e-mail para o endereço cujo assunto contém o texto.</summary>
    public async Task<EmailMessage> WaitForAsync(string address, string subjectContains)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (DateTime.UtcNow < deadline)
        {
            var found = _messages.FirstOrDefault(message =>
                string.Equals(message.ToAddress, address, StringComparison.OrdinalIgnoreCase)
                && message.Subject.Contains(subjectContains, StringComparison.OrdinalIgnoreCase));
            if (found is not null)
            {
                return found;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException($"Nenhum e-mail \"{subjectContains}\" para {address} em {Timeout.TotalSeconds:0} s.");
    }

    /// <summary>O token do link do e-mail (o que vai em <c>?token=</c>).</summary>
    public static string TokenFrom(EmailMessage message)
    {
        var match = TokenPattern().Match(message.Text);
        Assert.True(match.Success, $"O e-mail \"{message.Subject}\" não tem link com token.");
        return Uri.UnescapeDataString(match.Groups[1].Value);
    }

    [GeneratedRegex(@"[?&]token=([A-Za-z0-9_%\-]+)")]
    private static partial Regex TokenPattern();
}
