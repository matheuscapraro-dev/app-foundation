using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Foundation.Messaging;

/// <summary>
/// Spans e métricas da mensageria, iguais em todos os apps. Para exportar, o app acrescenta
/// <see cref="Name"/> às fontes e aos medidores do OpenTelemetry. Os atributos seguem as convenções de
/// mensageria do OpenTelemetry (status Development em 2026): ficam todos aqui para mudar num lugar só.
/// </summary>
public static class MessagingTelemetry
{
    public const string Name = "Foundation.Messaging";

    public static readonly ActivitySource ActivitySource = new(Name);

    public static readonly Meter Meter = new(Name);

    public static readonly Counter<long> Published =
        Meter.CreateCounter<long>("foundation.messaging.published", description: "Mensagens publicadas, por tipo e resultado (published, duplicate, failed).");

    public static readonly Counter<long> Consumed =
        Meter.CreateCounter<long>("foundation.messaging.consumed", description: "Mensagens recebidas, por consumidor, tipo e resultado (ack, duplicate, retry, dead_letter, expired).");

    public static readonly Histogram<double> ProcessDuration =
        Meter.CreateHistogram<double>("foundation.messaging.process.duration", unit: "s", description: "Tempo do handler por mensagem.");

    public static readonly Histogram<double> EndToEndLatency =
        Meter.CreateHistogram<double>("foundation.messaging.end_to_end.duration", unit: "s", description: "Da hora do evento (time) ao fim do processamento no consumidor.");

    public static readonly Counter<long> DeadLettered =
        Meter.CreateCounter<long>("foundation.messaging.dead_lettered", description: "Mensagens mandadas para a fila de falhas, por consumidor, tipo e motivo.");

    /// <summary>Mensagens gravadas na outbox (na transação da mudança que as originou), por tipo.</summary>
    public static readonly Counter<long> Recorded =
        Meter.CreateCounter<long>("foundation.messaging.outbox.recorded", description: "Mensagens gravadas na outbox, por tipo.");

    /// <summary>
    /// Da gravação na outbox à confirmação do barramento, por tipo. É o indicador do objetivo de
    /// publicação ("99% publicados em menos de 1 minuto"): mede o caminho todo do lado de quem publica.
    /// </summary>
    public static readonly Histogram<double> PublishLag =
        Meter.CreateHistogram(
            "foundation.messaging.outbox.publish_lag",
            unit: "s",
            description: "Da gravação na outbox à confirmação do barramento.",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10, 30, 60, 120, 300, 900, 3600] });

    /// <summary>Idade da mensagem mais antiga ainda não publicada na outbox, por tipo. Sobe sem parar se o publicador travar.</summary>
    public static readonly ObservableGauge<double> OutboxOldestAge =
        Meter.CreateObservableGauge(
            "foundation.messaging.outbox.oldest_age",
            () => OutboxState.Snapshot().Select(entry => new Measurement<double>(entry.OldestAgeSeconds, OutboxTags(entry))),
            unit: "s",
            description: "Idade da mensagem mais antiga não publicada na outbox.");

    /// <summary>Mensagens na outbox esperando publicação, por tipo (as com falha estão incluídas).</summary>
    public static readonly ObservableGauge<long> OutboxPending =
        Meter.CreateObservableGauge(
            "foundation.messaging.outbox.pending",
            () => OutboxState.Snapshot().Select(entry => new Measurement<long>(entry.Pending, OutboxTags(entry))),
            description: "Mensagens na outbox esperando publicação.");

    /// <summary>Das pendentes, quantas já falharam pelo menos uma vez (o barramento recusou ou não respondeu).</summary>
    public static readonly ObservableGauge<long> OutboxFailing =
        Meter.CreateObservableGauge(
            "foundation.messaging.outbox.failing",
            () => OutboxState.Snapshot().Select(entry => new Measurement<long>(entry.Failing, OutboxTags(entry))),
            description: "Mensagens pendentes na outbox que já falharam ao publicar.");

    /// <summary>Mensagens no stream que o consumidor ainda não recebeu: o atraso de quem lê.</summary>
    public static readonly ObservableGauge<long> ConsumerPending =
        Meter.CreateObservableGauge(
            "foundation.messaging.consumer.pending",
            () => BusState.Consumers().Select(entry => new Measurement<long>((long)entry.Pending, ConsumerTags(entry))),
            description: "Mensagens no stream que o consumidor ainda não recebeu.");

    /// <summary>Recebidas e ainda não confirmadas (em processamento ou esperando nova tentativa).</summary>
    public static readonly ObservableGauge<long> ConsumerAckPending =
        Meter.CreateObservableGauge(
            "foundation.messaging.consumer.ack_pending",
            () => BusState.Consumers().Select(entry => new Measurement<long>(entry.AckPending, ConsumerTags(entry))),
            description: "Mensagens recebidas pelo consumidor e ainda não confirmadas.");

    /// <summary>Mensagens entregues mais de uma vez e ainda não confirmadas.</summary>
    public static readonly ObservableGauge<long> ConsumerRedelivered =
        Meter.CreateObservableGauge(
            "foundation.messaging.consumer.redelivered",
            () => BusState.Consumers().Select(entry => new Measurement<long>(entry.Redelivered, ConsumerTags(entry))),
            description: "Mensagens entregues de novo ao consumidor e ainda não confirmadas.");

    /// <summary>Mensagens deste app na fila de falhas, por app que falhou ao consumir e tipo.</summary>
    public static readonly ObservableGauge<long> DeadLetters =
        Meter.CreateObservableGauge(
            "foundation.messaging.dead_letters",
            () => BusState.DeadLetters().Select(entry => new Measurement<long>(
                entry.Count,
                Tag(Tags.ConsumerApp, entry.ConsumerApp),
                Tag(Tags.Type, entry.Type))),
            description: "Mensagens publicadas por este app que estão na fila de falhas de algum consumidor.");

    public static class Tags
    {
        public const string System = "messaging.system";
        public const string Destination = "messaging.destination.name";
        public const string Operation = "messaging.operation.type";
        public const string MessageId = "messaging.message.id";
        public const string Consumer = "messaging.consumer.group.name";
        public const string Type = "cloudevents.event_type";
        public const string Outcome = "foundation.messaging.outcome";
        public const string Reason = "foundation.messaging.reason";
        public const string Outbox = "foundation.messaging.outbox";
        public const string Stream = "foundation.messaging.stream";
        public const string ConsumerApp = "foundation.messaging.consumer_app";
        public const string TenantId = "foundation.tenant.id";
        public const string Entity = "cloudevents.event_subject";
        public const string StreamSequence = "foundation.messaging.stream_sequence";
    }

    internal static KeyValuePair<string, object?> Tag(string name, object? value) => new(name, value);

    private static KeyValuePair<string, object?>[] OutboxTags(OutboxState.Entry entry) =>
        [Tag(Tags.Outbox, entry.Outbox), Tag(Tags.Type, entry.Type)];

    private static KeyValuePair<string, object?>[] ConsumerTags(ConsumerStatus status) =>
        [Tag(Tags.Stream, status.Stream), Tag(Tags.Consumer, status.Name)];
}

/// <summary>
/// A última leitura da outbox de cada <c>DbContext</c> (um app pode ter mais de uma), por tipo, para os
/// medidores observáveis. Cada leitura substitui a anterior daquela outbox: tipo que esvaziou some.
/// </summary>
internal static class OutboxState
{
    private static readonly ConcurrentDictionary<string, IReadOnlyList<Entry>> Outboxes = new(StringComparer.Ordinal);

    public static void Record(string outbox, IReadOnlyList<Entry> entries) => Outboxes[outbox] = entries;

    public static IReadOnlyList<Entry> Snapshot() => [.. Outboxes.Values.SelectMany(entries => entries)];

    /// <param name="OldestAgeSeconds">Idade da mais antiga pendente; zero quando não há pendente.</param>
    internal sealed record Entry(string Outbox, string Type, long Pending, long Failing, double OldestAgeSeconds);
}

/// <summary>A última leitura do barramento feita por <see cref="BusMetricsService"/>.</summary>
internal static class BusState
{
    private static IReadOnlyList<ConsumerStatus> _consumers = [];
    private static IReadOnlyList<DeadLetterCount> _deadLetters = [];

    public static IReadOnlyList<ConsumerStatus> Consumers() => Volatile.Read(ref _consumers);

    public static IReadOnlyList<DeadLetterCount> DeadLetters() => Volatile.Read(ref _deadLetters);

    public static void Record(IReadOnlyList<ConsumerStatus> consumers, IReadOnlyList<DeadLetterCount> deadLetters)
    {
        Volatile.Write(ref _consumers, consumers);
        Volatile.Write(ref _deadLetters, deadLetters);
    }
}