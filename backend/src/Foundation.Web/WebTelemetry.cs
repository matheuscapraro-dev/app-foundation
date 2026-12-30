using Microsoft.AspNetCore.Http;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Foundation.Web;

public static class WebTelemetry
{
    /// <summary>As rotas de <see cref="WebDependencyInjection.MapFoundationHealthChecks"/>.</summary>
    private static readonly PathString HealthPaths = "/health";

    /// <summary>
    /// A telemetria das requisições, encadeada na comum (<c>AddFoundationTelemetry</c>): um trace por
    /// requisição e as métricas do ASP.NET Core (servidor, rotas, limites de requisição). Ficam fora dos
    /// traces as rotas de saúde, chamadas a cada poucos segundos, e as que o app indicar em
    /// <paramref name="untracedPaths"/> (ex.: um stream, que é uma requisição de minutos).
    /// </summary>
    public static IOpenTelemetryBuilder WithFoundationWebTelemetry(this IOpenTelemetryBuilder telemetry, params string[] untracedPaths)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        ArgumentNullException.ThrowIfNull(untracedPaths);

        PathString[] untraced = [HealthPaths, .. untracedPaths.Select(path => new PathString(path))];

        return telemetry
            .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation(aspNet => aspNet.Filter = context =>
                !Array.Exists(untraced, path => context.Request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase))))
            .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation());
    }
}
