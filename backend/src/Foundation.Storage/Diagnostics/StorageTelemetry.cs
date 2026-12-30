using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Foundation.Storage.Diagnostics;

/// <summary>
/// Traces e métricas do storage. O app liga com <c>AddSource(StorageTelemetry.Name)</c> e
/// <c>AddMeter(StorageTelemetry.Name)</c> no OpenTelemetry. As tags são operação, container,
/// provedor e resultado; nunca a chave nem o nome do arquivo (podem identificar alguém).
/// </summary>
public static class StorageTelemetry
{
    public const string Name = "Foundation.Storage";

    internal static readonly ActivitySource Source = new(Name);

    private static readonly Meter Meter = new(Name);

    internal static readonly Counter<long> Operations = Meter.CreateCounter<long>(
        "foundation.storage.operations", description: "Operações no storage, por resultado.");

    internal static readonly Histogram<double> Duration = Meter.CreateHistogram<double>(
        "foundation.storage.duration", unit: "s", description: "Tempo de cada operação no storage.");

    internal static readonly Counter<long> Bytes = Meter.CreateCounter<long>(
        "foundation.storage.bytes", unit: "By", description: "Bytes gravados e lidos (inteiros ou o trecho pedido).");
}
