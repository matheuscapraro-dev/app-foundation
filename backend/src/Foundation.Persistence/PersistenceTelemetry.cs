using System.Diagnostics;
using System.Diagnostics.Metrics;
using Foundation.Application;

namespace Foundation.Persistence;

/// <summary>
/// Spans e métricas da entrega de eventos de domínio. O app registra o nome no OpenTelemetry
/// (<c>AddSource(PersistenceTelemetry.Name)</c> e <c>AddMeter(PersistenceTelemetry.Name)</c>).
/// </summary>
public static class PersistenceTelemetry
{
    public const string Name = "Foundation.Persistence";

    /// <summary>Empresa de origem do evento, no span da entrega.</summary>
    public const string TenantTag = TelemetryTags.TenantId;

    internal static readonly ActivitySource ActivitySource = new(Name);

    internal static readonly Meter Meter = new(Name);

    internal static readonly Counter<long> OutboxMessagesProcessed =
        Meter.CreateCounter<long>("foundation.outbox.processed", description: "Eventos de domínio entregues pela outbox, por resultado (success/failure).");

    internal static readonly Histogram<double> OutboxDeliveryLag =
        Meter.CreateHistogram<double>("foundation.outbox.delivery_lag", unit: "s", description: "Tempo entre o evento de domínio acontecer e ser entregue.");
}
