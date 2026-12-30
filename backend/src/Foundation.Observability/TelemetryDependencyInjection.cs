using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Foundation.Observability;

/// <summary>Os nomes que a telemetria de todo app combina.</summary>
public static class TelemetryConventions
{
    /// <summary>
    /// Todas as fontes de trace e métrica dos pacotes da Foundation (aplicação, persistência, storage,
    /// mensageria): pacote novo que siga o prefixo entra sozinho, sem o app mudar nada.
    /// </summary>
    public const string PlatformSources = "Foundation.*";

    /// <summary>
    /// O ambiente da plataforma (acc, prod) em <c>deployment.environment.name</c>. Sem ele, vale o do
    /// .NET, que é "Production" em todo servidor e não distingue um do outro.
    /// </summary>
    public const string EnvironmentKey = "Telemetry:Environment";

    /// <summary>Com esta variável definida, a telemetria sai por OTLP; sem ela, nada é exportado.</summary>
    public const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";
}

public static class TelemetryDependencyInjection
{
    /// <summary>
    /// Logs, traces e métricas pelo OpenTelemetry, iguais em todo processo. Liga as fontes da
    /// plataforma (<see cref="TelemetryConventions.PlatformSources"/>), as do app (<paramref name="appSources"/>,
    /// que valem para trace e métrica), o HTTP de saída, o runtime e o Postgres. A exportação OTLP só
    /// liga com <see cref="TelemetryConventions.OtlpEndpointKey"/> definido, então rodar sem coletor não
    /// gera ruído; amostragem, protocolo e cabeçalhos seguem as variáveis padrão <c>OTEL_*</c>. Fora do
    /// ambiente de desenvolvimento, o console sai em JSON, uma linha por log. O que é só de um processo
    /// (as requisições da API, por exemplo) entra encadeado no retorno.
    /// </summary>
    public static IOpenTelemetryBuilder AddFoundationTelemetry(
        this IHostApplicationBuilder builder,
        string serviceName,
        params string[] appSources)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        ArgumentNullException.ThrowIfNull(appSources);

        if (!builder.Environment.IsDevelopment())
        {
            // Uma linha JSON por log: é o formato que agregadores de log esperam em produção.
            builder.Logging.AddJsonConsole(console =>
            {
                console.IncludeScopes = true;
                console.UseUtcTimestamp = true;
                console.TimestampFormat = "O";
            });
        }

        // Uma linha por chamada HTTP de saída e por tentativa do Polly só repete o que o rastro já mostra
        // (destino, status, duração) e enterra o que importa: ficam os avisos e erros. Para ver tudo de
        // novo (investigando uma integração), o app registra outro filtro depois deste.
        builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
        builder.Logging.AddFilter("Polly", LogLevel.Warning);

        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        var environment = builder.Configuration[TelemetryConventions.EnvironmentKey] ?? builder.Environment.EnvironmentName;
        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(serviceName, serviceVersion: ServiceVersion())
                .AddAttributes([new("deployment.environment.name", environment)]))
            .WithTracing(tracing => tracing
                .AddSource([TelemetryConventions.PlatformSources, NpgsqlSource, .. appSources])
                .AddHttpClientInstrumentation())
            .WithMetrics(metrics => metrics
                .AddMeter([TelemetryConventions.PlatformSources, NpgsqlSource, .. appSources])
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation());

        if (!string.IsNullOrWhiteSpace(builder.Configuration[TelemetryConventions.OtlpEndpointKey]))
        {
            telemetry.UseOtlpExporter();
            // O log exportado já leva o trace_id e o span_id do rastro; o escopo que o .NET abre com
            // TraceId, SpanId e ParentId só os repetiria em cada linha.
            builder.Services.Configure<LoggerFactoryOptions>(options => options.ActivityTrackingOptions = ActivityTrackingOptions.None);
        }

        return telemetry;
    }

    /// <summary>O driver do Postgres publica traces e métricas com este nome; sem banco, não emite nada.</summary>
    private const string NpgsqlSource = "Npgsql";

    /// <summary>A versão de quem roda (o executável do app), não a do pacote.</summary>
    internal static string ServiceVersion() =>
        (Assembly.GetEntryAssembly() ?? typeof(TelemetryDependencyInjection).Assembly)
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
}
