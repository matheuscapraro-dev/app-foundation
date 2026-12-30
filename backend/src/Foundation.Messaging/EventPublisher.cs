using System.Diagnostics;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using Foundation.Contracts;

namespace Foundation.Messaging;

/// <summary>Publica no JetStream. Só confirma depois que o stream gravou; republicar o mesmo id não duplica.</summary>
public interface IEventPublisher
{
    /// <exception cref="ContractViolationException">A mensagem não segue o contrato do tipo dela.</exception>
    /// <exception cref="PublishFailedException">O barramento não confirmou a gravação.</exception>
    Task<PublishReceipt> PublishAsync(CloudEvent message, string subject, CancellationToken cancellationToken);
}

/// <param name="Duplicate">O stream já tinha uma mensagem com esse id (republicação depois de uma queda): nada foi gravado de novo.</param>
public sealed record PublishReceipt(string Stream, ulong Sequence, bool Duplicate);

public sealed class ContractViolationException(string type, IReadOnlyList<ContractViolation> violations)
    : Exception($"A mensagem {type} não segue o contrato: {string.Join("; ", violations.Select(violation => $"{violation.Location} {violation.Message}"))}")
{
    public IReadOnlyList<ContractViolation> Violations { get; } = violations;
}

public sealed class PublishFailedException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>Cabeçalhos NATS que a mensageria escreve além do envelope (para ferramentas e filtros).</summary>
public static class MessageHeaders
{
    /// <summary>Deduplicação do JetStream na janela do stream.</summary>
    public const string MessageId = "Nats-Msg-Id";
    public const string Type = "ce-type";
    public const string TraceParent = "traceparent";
    public const string DeadLetterReason = "foundation-dlq-reason";
    public const string DeadLetterConsumer = "foundation-dlq-consumer";
    public const string DeadLetterOriginalSubject = "foundation-dlq-subject";
    public const string DeadLetterDeliveries = "foundation-dlq-deliveries";

    /// <summary>
    /// Texto livre para um cabeçalho. Cabeçalho do NATS é ASCII: acento chegaria trocado por "?". Codifica
    /// como na URL (<c>Conex%C3%A3o</c>); <see cref="DecodeText"/> desfaz na leitura.
    /// </summary>
    public static string EncodeText(string text) => Uri.EscapeDataString(text);

    public static string DecodeText(string text) => Uri.UnescapeDataString(text);
}

internal sealed class JetStreamEventPublisher(INatsConnection connection, IOptions<MessagingOptions> options) : IEventPublisher
{
    private readonly NatsJSContext _jetStream = new(connection);

    public async Task<PublishReceipt> PublishAsync(CloudEvent message, string subject, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        // Publicada pela outbox, a mensagem sai de um laço em segundo plano, sem atividade corrente: o
        // envio entra no trace de quem a gravou (o traceparent do envelope). Assim o clique, a gravação
        // e a publicação aparecem num trace só, e o consumidor liga o dele a este.
        var parent = Activity.Current is null ? message.ProducerContext() ?? default : default;
        using var activity = MessagingTelemetry.ActivitySource.StartActivity($"send {message.Type}", ActivityKind.Producer, parent);
        activity?.SetTag(MessagingTelemetry.Tags.System, "nats");
        activity?.SetTag(MessagingTelemetry.Tags.Operation, "send");
        activity?.SetTag(MessagingTelemetry.Tags.Destination, subject);
        activity?.SetTag(MessagingTelemetry.Tags.MessageId, message.Id);
        activity?.SetTag(MessagingTelemetry.Tags.Type, message.Type);
        activity?.SetTag(MessagingTelemetry.Tags.Entity, message.Subject);
        activity?.SetTag(MessagingTelemetry.Tags.TenantId, message.TenantId);

        if (options.Value.ValidateOnPublish)
        {
            var violations = ContractSchemas.Validate(message.ToJsonElement());
            if (violations.Count > 0)
            {
                Count(message.Type, "invalid");
                activity?.SetStatus(ActivityStatusCode.Error, "contract");
                throw new ContractViolationException(message.Type, violations);
            }
        }

        var headers = new NatsHeaders
        {
            [MessageHeaders.Type] = message.Type,
        };
        if (message.TraceParent is { } traceParent)
        {
            headers[MessageHeaders.TraceParent] = traceParent;
        }

        PubAckResponse ack;
        try
        {
            ack = await _jetStream.PublishAsync(
                subject,
                message.ToJsonBytes(),
                opts: new NatsJSPubOpts { MsgId = message.Id.ToString() },
                headers: headers,
                cancellationToken: cancellationToken);
            ack.ThrowIfRefused();
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Count(message.Type, "failed");
            activity?.SetStatus(ActivityStatusCode.Error, "publish");
            throw new PublishFailedException($"O barramento não confirmou {message.Type} ({message.Id}) em {subject}.", exception);
        }

        Count(message.Type, ack.Duplicate ? "duplicate" : "published");
        activity?.SetTag(MessagingTelemetry.Tags.StreamSequence, (long)ack.Seq);
        return new PublishReceipt(ack.Stream ?? string.Empty, ack.Seq, ack.Duplicate);
    }

    private static void Count(string type, string outcome) =>
        MessagingTelemetry.Published.Add(1, MessagingTelemetry.Tag(MessagingTelemetry.Tags.Type, type), MessagingTelemetry.Tag(MessagingTelemetry.Tags.Outcome, outcome));
}

internal static class PubAckExtensions
{
    /// <summary>
    /// Falha só se o stream recusou. Diferente do <c>EnsureSuccess</c> do NATS.Net, duplicata não é erro:
    /// é a republicação depois de uma queda, e a mensagem já está gravada.
    /// </summary>
    public static void ThrowIfRefused(this PubAckResponse ack)
    {
        if (ack.Error is { } error)
        {
            throw new NatsJSApiException(error);
        }
    }
}
