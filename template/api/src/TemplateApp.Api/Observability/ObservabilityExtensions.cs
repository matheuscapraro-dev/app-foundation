using TemplateApp.Infrastructure.Observability;
using Foundation.Web;

namespace TemplateApp.Api.Observability;

internal static class ObservabilityExtensions
{
    public const string ServiceName = "templateapp-api";

    /// <summary>
    /// A telemetria comum a todos os processos (ver <see cref="TelemetrySetup"/>) mais a das
    /// requisições HTTP. As rotas de saúde a plataforma já deixa fora dos traces; rota longa (um
    /// stream) entra como argumento.
    /// </summary>
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        builder.AddAppTelemetry(ServiceName).WithFoundationWebTelemetry();
        return builder;
    }
}
