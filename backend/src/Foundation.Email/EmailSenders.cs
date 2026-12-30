using System.ComponentModel.DataAnnotations;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Application.Email;

namespace Foundation.Email;

public enum EmailProvider
{
    /// <summary>Não envia: escreve o e-mail (com o link) no log. Só para desenvolvimento.</summary>
    Log = 0,

    /// <summary>Brevo, pela API HTTP de e-mail transacional.</summary>
    Brevo = 1,
}

/// <summary>A seção <c>Email</c> da configuração.</summary>
public sealed class EmailOptions : IValidatableObject
{
    public const string SectionName = "Email";

    public EmailProvider Provider { get; init; } = EmailProvider.Log;

    /// <summary>Remetente. O domínio precisa de SPF, DKIM e DMARC configurados no provedor.</summary>
    [Required]
    [EmailAddress]
    public string FromAddress { get; init; } = "nao-responda@localhost.test";

    [Required]
    public string FromName { get; init; } = "Foundation";

    public BrevoOptions Brevo { get; init; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Provider == EmailProvider.Brevo && string.IsNullOrWhiteSpace(Brevo.ApiKey))
        {
            yield return new ValidationResult(
                "Email:Brevo:ApiKey é obrigatório com Email:Provider = Brevo. Use `dotnet user-secrets` ou variável de ambiente.",
                [nameof(Brevo)]);
        }
    }
}

public sealed class BrevoOptions
{
    public string ApiKey { get; init; } = string.Empty;

    public Uri BaseAddress { get; init; } = new("https://api.brevo.com/");
}

/// <summary>
/// Desenvolvimento: o e-mail não sai, vai para o log, com o link inteiro, para dar para clicar.
/// Fora de desenvolvimento o corpo fica de fora: o link de um convite vale como senha temporária, e
/// esquecer o Email:Provider num ambiente de verdade não pode deixá-lo no log.
/// </summary>
internal sealed partial class LogEmailSender(ILogger<LogEmailSender> logger, IHostEnvironment environment) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (environment.IsDevelopment())
        {
            LogEmail(message.ToAddress, message.Subject, message.Text);
        }
        else
        {
            LogEmailWithoutBody(message.Subject);
        }

        return Task.CompletedTask;
    }

    [LoggerMessage(
        EventId = 3001,
        Level = LogLevel.Error,
        Message = "E-mail NÃO enviado: Email:Provider = Log fora de desenvolvimento. Configure o provedor. Assunto: {Subject}")]
    private partial void LogEmailWithoutBody(string subject);

    [LoggerMessage(
        EventId = 3000,
        Level = LogLevel.Warning,
        Message = "E-mail NÃO enviado (Email:Provider = Log) para {To}: {Subject}\n{Body}")]
    private partial void LogEmail(string to, string subject, string body);
}

/// <summary>Envio pela API HTTP do Brevo (<c>POST /v3/smtp/email</c>). Erro HTTP vira exceção: a outbox tenta de novo.</summary>
internal sealed class BrevoEmailSender(HttpClient http, IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var payload = new BrevoEmail(
            new BrevoContact(settings.FromAddress, settings.FromName),
            [new BrevoContact(message.ToAddress, message.ToName)],
            message.Subject,
            message.Html,
            message.Text);

        using var response = await http.PostAsJsonAsync("v3/smtp/email", payload, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"Brevo recusou o e-mail ({(int)response.StatusCode}): {body[..Math.Min(body.Length, 500)]}",
                inner: null,
                response.StatusCode);
        }
    }

    private sealed record BrevoContact(
        [property: JsonPropertyName("email")] string Email,
        [property: JsonPropertyName("name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name);

    private sealed record BrevoEmail(
        [property: JsonPropertyName("sender")] BrevoContact Sender,
        [property: JsonPropertyName("to")] IReadOnlyList<BrevoContact> To,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("htmlContent")] string HtmlContent,
        [property: JsonPropertyName("textContent")] string TextContent);
}
