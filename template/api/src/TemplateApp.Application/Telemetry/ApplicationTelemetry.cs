using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace TemplateApp.Application.Telemetry;

/// <summary>
/// Fonte única de spans e métricas de negócio do app, registrada no OpenTelemetry por todo processo.
/// Métrica nova entra neste arquivo, com nome <c>templateapp.assunto.medida</c>, para ficar fácil de achar.
/// </summary>
public static class ApplicationTelemetry
{
    public const string Name = "TemplateApp";

    public static readonly ActivitySource ActivitySource = new(Name);

    public static readonly Meter Meter = new(Name);
}
