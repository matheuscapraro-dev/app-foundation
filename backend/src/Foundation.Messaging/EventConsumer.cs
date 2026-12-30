using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;

namespace Foundation.Messaging;

/// <summary>Uma mensagem entregue a um handler.</summary>
/// <param name="Delivery">Qual entrega é esta (1 na primeira; sobe a cada nova tentativa).</param>
/// <param name="Consumer">O nome do consumidor durável: é a chave da inbox junto com o id da mensagem.</param>
public sealed record ReceivedEvent(CloudEvent Message, string Subject, int Delivery, string Consumer);

public enum HandleKind
{
    /// <summary>Processada (ou já tinha sido): confirma.</summary>
    Done = 0,

    /// <summary>Falha passageira: entrega de novo mais tarde.</summary>
    Retry,

    /// <summary>Nunca vai dar certo do jeito que está: vai para a fila de falhas, com o motivo.</summary>
    Reject,
}

/// <param name="Reason">Por que tentar de novo ou recusar; vai para o log e para a fila de falhas. Sem dado pessoal.</param>
public sealed record HandleResult(HandleKind Kind, TimeSpan? Delay = null, string? Reason = null)
{
    public static HandleResult Done { get; } = new(HandleKind.Done);

    public static HandleResult Retry(string reason, TimeSpan? delay = null) => new(HandleKind.Retry, delay, reason);

    public static HandleResult Reject(string reason) => new(HandleKind.Reject, Reason: reason);
}

/// <summary>
/// Trata as mensagens de um consumidor. Erro esperado volta como <see cref="HandleResult"/>; exceção
/// é tratada como falha passageira (entrega de novo) e registrada como erro.
/// </summary>
public interface IMessageHandler
{
    Task<HandleResult> HandleAsync(ReceivedEvent message, CancellationToken cancellationToken);
}

/// <summary>
/// A mensagem que o escopo está tratando, para quem grava sem receber o <see cref="ReceivedEvent"/> saber de
/// onde veio (a auditoria assina com o app que a publicou). Fora de um consumidor, é nula.
/// </summary>
public sealed class CurrentMessage
{
    public ReceivedEvent? Value { get; internal set; }
}

/// <summary>Um consumidor durável do JetStream.</summary>
/// <param name="Name">Nome durável, único no stream: <c>&lt;app&gt;-&lt;finalidade&gt;</c> (<c>worker-contacts</c>).</param>
/// <param name="FilterSubjects">Os assuntos que interessam (<c>foundation.crm.contact.created.v1.*</c>).</param>
public sealed record ConsumerDefinition(string Name, string Stream, IReadOnlyList<string> FilterSubjects)
{
    /// <summary>Esperas entre as tentativas. Esgotadas, a mensagem vai para a fila de falhas.</summary>
    public IReadOnlyList<TimeSpan> BackOff { get; init; } =
    [
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(2),
    ];

    /// <summary>Quanto o barramento espera a confirmação antes de entregar de novo (handler travado).</summary>
    public TimeSpan AckWait { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Quantas mensagens podem estar em processamento ao mesmo tempo, somando as instâncias: o controle de vazão.</summary>
    public int MaxAckPending { get; init; } = 64;

    /// <summary>
    /// Na criação, começa pelas mensagens que chegarem dali em diante, sem ler o histórico do stream. O
    /// padrão (falso) lê tudo o que o stream ainda guarda: um consumidor novo não perde nada.
    /// </summary>
    public bool StartWithNewMessages { get; init; }

    /// <summary>Some sozinho depois deste tempo sem ninguém consumindo. Nulo: dura para sempre (o normal).</summary>
    public TimeSpan? InactiveThreshold { get; init; }

    /// <summary>Total de entregas: a primeira mais uma por espera.</summary>
    public int MaxDeliver => BackOff.Count + 1;
}

internal sealed partial class EventConsumerService<THandler>(
    ConsumerDefinition definition,
    INatsConnection connection,
    IServiceScopeFactory scopes,
    StreamReadiness readiness,
    IOptions<MessagingOptions> options,
    TimeProvider timeProvider,
    ILogger<EventConsumerService<THandler>> logger) : BackgroundService
    where THandler : class, IMessageHandler
{
    private static readonly TimeSpan MaxReconnectDelay = TimeSpan.FromMinutes(1);

    private readonly NatsJSContext _jetStream = new(connection);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await readiness.Ready.WaitAsync(stoppingToken);

        var delay = TimeSpan.FromSeconds(1);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var consumer = await _jetStream.CreateOrUpdateConsumerAsync(definition.Stream, Config(), stoppingToken);
                LogListening(definition.Name, definition.Stream);
                delay = TimeSpan.FromSeconds(1);
                await foreach (var message in consumer.ConsumeAsync<byte[]>(cancellationToken: stoppingToken))
                {
                    await ProcessAsync(message, stoppingToken);
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogConsumerFailed(exception, definition.Name, delay.TotalSeconds);
                await Task.Delay(delay, timeProvider, stoppingToken);
                delay = delay * 2 < MaxReconnectDelay ? delay * 2 : MaxReconnectDelay;
            }
        }
    }

    internal ConsumerConfig Config() => new(definition.Name)
    {
        DurableName = definition.Name,
        FilterSubjects = [.. definition.FilterSubjects],
        AckPolicy = ConsumerConfigAckPolicy.Explicit,
        DeliverPolicy = definition.StartWithNewMessages ? ConsumerConfigDeliverPolicy.New : ConsumerConfigDeliverPolicy.All,
        InactiveThreshold = definition.InactiveThreshold ?? TimeSpan.Zero,
        AckWait = definition.AckWait,
        MaxAckPending = definition.MaxAckPending,
        MaxDeliver = definition.MaxDeliver,
    };

    private async Task ProcessAsync(INatsJSMsg<byte[]> message, CancellationToken stoppingToken)
    {
        var delivery = (int)(message.Metadata?.NumDelivered ?? 1);
        CloudEvent received;
        try
        {
            received = CloudEvent.Parse(message.Data);
        }
        catch (JsonException)
        {
            await DeadLetterAsync(message, type: "unreadable", delivery, "Envelope ilegível.", stoppingToken);
            return;
        }

        var links = received.ProducerContext() is { } producer ? new[] { new ActivityLink(producer) } : null;
        using var activity = MessagingTelemetry.ActivitySource.StartActivity(
            $"process {received.Type}", ActivityKind.Consumer, parentContext: default, links: links);
        activity?.SetTag(MessagingTelemetry.Tags.System, "nats");
        activity?.SetTag(MessagingTelemetry.Tags.Operation, "process");
        activity?.SetTag(MessagingTelemetry.Tags.Destination, message.Subject);
        activity?.SetTag(MessagingTelemetry.Tags.Consumer, definition.Name);
        activity?.SetTag(MessagingTelemetry.Tags.MessageId, received.Id);
        activity?.SetTag(MessagingTelemetry.Tags.Type, received.Type);

        using var logScope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["message_id"] = received.Id,
            ["message_type"] = received.Type,
            ["tenant_id"] = received.TenantId,
            ["consumer"] = definition.Name,
        });

        var now = timeProvider.GetUtcNow();
        if (received.ExpiresAt is { } expiresAt && expiresAt <= now)
        {
            await DeadLetterAsync(message, received.Type, delivery, "Comando vencido antes de ser executado.", stoppingToken, outcome: "expired");
            return;
        }

        var started = Stopwatch.GetTimestamp();
        HandleResult result;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var current = new ReceivedEvent(received, message.Subject, delivery, definition.Name);
            scope.ServiceProvider.GetRequiredService<CurrentMessage>().Value = current;
            var handler = scope.ServiceProvider.GetRequiredService<THandler>();
            result = await handler.HandleAsync(current, stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // Exceção é bug ou falha inesperada: tenta de novo, e fica no log como erro.
            LogHandlerCrashed(exception, definition.Name, received.Type, delivery);
            result = HandleResult.Retry("Erro inesperado no handler. O trace tem o detalhe.");
        }

        MessagingTelemetry.ProcessDuration.Record(
            Stopwatch.GetElapsedTime(started).TotalSeconds,
            MessagingTelemetry.Tag(MessagingTelemetry.Tags.Consumer, definition.Name),
            MessagingTelemetry.Tag(MessagingTelemetry.Tags.Type, received.Type));

        switch (result.Kind)
        {
            case HandleKind.Done:
                await message.AckAsync(cancellationToken: stoppingToken);
                Count(received.Type, "ack");
                MessagingTelemetry.EndToEndLatency.Record(
                    (timeProvider.GetUtcNow() - received.Time).TotalSeconds,
                    MessagingTelemetry.Tag(MessagingTelemetry.Tags.Consumer, definition.Name),
                    MessagingTelemetry.Tag(MessagingTelemetry.Tags.Type, received.Type));
                break;

            case HandleKind.Reject:
                activity?.SetStatus(ActivityStatusCode.Error, "rejected");
                await DeadLetterAsync(message, received.Type, delivery, result.Reason ?? "Recusada pelo handler.", stoppingToken);
                break;

            case HandleKind.Retry when delivery >= definition.MaxDeliver:
                activity?.SetStatus(ActivityStatusCode.Error, "max_deliveries");
                await DeadLetterAsync(message, received.Type, delivery, $"Tentativas esgotadas ({delivery}). Última falha: {result.Reason}", stoppingToken);
                break;

            default:
                var wait = result.Delay ?? definition.BackOff[Math.Min(delivery - 1, definition.BackOff.Count - 1)];
                await message.NakAsync(delay: wait, cancellationToken: stoppingToken);
                Count(received.Type, "retry");
                LogRetry(definition.Name, received.Type, delivery, wait.TotalSeconds, result.Reason);
                break;
        }
    }

    /// <summary>
    /// Copia a mensagem (corpo original, inteiro) para a fila de falhas com o motivo e encerra a entrega.
    /// Se nem a fila de falhas aceitar, não confirma: a mensagem volta mais tarde e nada se perde.
    /// </summary>
    private async Task DeadLetterAsync(INatsJSMsg<byte[]> message, string type, int delivery, string reason, CancellationToken stoppingToken, string outcome = "dead_letter")
    {
        var headers = new NatsHeaders
        {
            [MessageHeaders.MessageId] = $"{message.Metadata?.Sequence.Stream}:{definition.Name}",
            [MessageHeaders.DeadLetterReason] = MessageHeaders.EncodeText(reason),
            [MessageHeaders.DeadLetterConsumer] = definition.Name,
            [MessageHeaders.DeadLetterOriginalSubject] = message.Subject,
            [MessageHeaders.DeadLetterDeliveries] = delivery.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };

        try
        {
            var ack = await _jetStream.PublishAsync(options.Value.DeadLetterSubject(type), message.Data, headers: headers, cancellationToken: stoppingToken);
            ack.ThrowIfRefused();
            await message.AckTerminateAsync(cancellationToken: stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            LogDeadLetterFailed(exception, definition.Name, type);
            await message.NakAsync(delay: TimeSpan.FromMinutes(1), cancellationToken: stoppingToken);
            return;
        }

        Count(type, outcome);
        MessagingTelemetry.DeadLettered.Add(
            1,
            MessagingTelemetry.Tag(MessagingTelemetry.Tags.Consumer, definition.Name),
            MessagingTelemetry.Tag(MessagingTelemetry.Tags.Type, type),
            MessagingTelemetry.Tag(MessagingTelemetry.Tags.Reason, outcome));
        LogDeadLettered(definition.Name, type, delivery, reason);
    }

    private void Count(string type, string outcome) =>
        MessagingTelemetry.Consumed.Add(
            1,
            MessagingTelemetry.Tag(MessagingTelemetry.Tags.Consumer, definition.Name),
            MessagingTelemetry.Tag(MessagingTelemetry.Tags.Type, type),
            MessagingTelemetry.Tag(MessagingTelemetry.Tags.Outcome, outcome));

    [LoggerMessage(EventId = 9100, Level = LogLevel.Information, Message = "Consumidor {Consumer} ouvindo o stream {Stream}")]
    private partial void LogListening(string consumer, string stream);

    [LoggerMessage(EventId = 9101, Level = LogLevel.Error, Message = "Consumidor {Consumer} caiu; volta em {DelaySeconds} s")]
    private partial void LogConsumerFailed(Exception exception, string consumer, double delaySeconds);

    [LoggerMessage(EventId = 9102, Level = LogLevel.Error, Message = "Handler de {Consumer} lançou exceção em {Type} (entrega {Delivery})")]
    private partial void LogHandlerCrashed(Exception exception, string consumer, string type, int delivery);

    [LoggerMessage(EventId = 9103, Level = LogLevel.Warning, Message = "{Consumer}: {Type} vai ser entregue de novo (entrega {Delivery}, espera {WaitSeconds} s): {Reason}")]
    private partial void LogRetry(string consumer, string type, int delivery, double waitSeconds, string? reason);

    [LoggerMessage(EventId = 9104, Level = LogLevel.Error, Message = "{Consumer}: {Type} foi para a fila de falhas depois de {Delivery} entregas: {Reason}")]
    private partial void LogDeadLettered(string consumer, string type, int delivery, string reason);

    [LoggerMessage(EventId = 9105, Level = LogLevel.Critical, Message = "{Consumer}: a fila de falhas não aceitou {Type}; a mensagem continua no stream e volta em 1 minuto")]
    private partial void LogDeadLetterFailed(Exception exception, string consumer, string type);
}
