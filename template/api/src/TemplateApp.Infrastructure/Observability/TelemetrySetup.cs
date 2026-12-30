using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using TemplateApp.Application.Telemetry;
using Foundation.Observability;

namespace TemplateApp.Infrastructure.Observability;

public static class TelemetrySetup
{
    /// <summary>
    /// Logs, traces e métricas iguais em todos os processos (API e worker): o que é comum vem da
    /// plataforma (<c>AddFoundationTelemetry</c>: fontes da plataforma, HTTP de saída, runtime, Postgres,
    /// OTLP quando <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> está definido); aqui entra a fonte do app.
    /// Cada processo encadeia no retorno a instrumentação que só ele tem (ex.: HTTP na API).
    /// </summary>
    public static IOpenTelemetryBuilder AddAppTelemetry(this IHostApplicationBuilder builder, string serviceName) =>
        builder.AddFoundationTelemetry(serviceName, ApplicationTelemetry.Name);
}
