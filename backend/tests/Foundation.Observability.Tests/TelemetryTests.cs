using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Foundation.Observability.Tests;

/// <summary>
/// A telemetria montada como um processo monta a dele. As fontes de trace e métrica são globais no
/// processo, então cada prova usa nomes só dela e filtra o que foi exportado por eles.
/// </summary>
public class TelemetryTests
{
    private const string AppSource = "Exemplo.Vendas.Telemetria";

    [Fact]
    public async Task Traces_of_the_platform_and_of_the_app_are_exported_and_others_are_not()
    {
        List<Activity> exported = [];
        using var host = Build(builder => builder
            .AddFoundationTelemetry("servico-de-prova", AppSource)
            .WithTracing(tracing => tracing.AddInMemoryExporter(exported)));
        await host.StartAsync(TestContext.Current.CancellationToken);

        using (var platform = new ActivitySource("Foundation.ProvaDeTrace"))
        using (var app = new ActivitySource(AppSource))
        using (var other = new ActivitySource("Outra.Biblioteca.ProvaDeTrace"))
        {
            platform.StartActivity("plataforma")?.Dispose();
            app.StartActivity("app")?.Dispose();
            other.StartActivity("outra")?.Dispose();
        }

        var names = exported.Select(activity => activity.Source.Name).ToArray();
        Assert.Contains("Foundation.ProvaDeTrace", names);
        Assert.Contains(AppSource, names);
        Assert.DoesNotContain("Outra.Biblioteca.ProvaDeTrace", names);
    }

    [Fact]
    public async Task Metrics_of_the_platform_and_of_the_app_are_exported()
    {
        List<Metric> exported = [];
        using var host = Build(builder => builder
            .AddFoundationTelemetry("servico-de-prova", "Exemplo.Vendas.Metricas")
            .WithMetrics(metrics => metrics.AddInMemoryExporter(exported)));
        await host.StartAsync(TestContext.Current.CancellationToken);

        using (var platform = new Meter("Foundation.ProvaDeMetrica"))
        using (var app = new Meter("Exemplo.Vendas.Metricas"))
        using (var other = new Meter("Outra.Biblioteca.ProvaDeMetrica"))
        {
            platform.CreateCounter<long>("prova.plataforma").Add(1);
            app.CreateCounter<long>("prova.app").Add(1);
            other.CreateCounter<long>("prova.outra").Add(1);
            host.Services.GetRequiredService<MeterProvider>().ForceFlush();
        }

        var names = exported.Select(metric => metric.Name).ToArray();
        Assert.Contains("prova.plataforma", names);
        Assert.Contains("prova.app", names);
        Assert.DoesNotContain("prova.outra", names);
    }

    [Fact]
    public async Task The_resource_names_the_service_and_the_platform_environment()
    {
        using var host = Build(
            builder => builder.AddFoundationTelemetry("servico-de-prova"),
            new Dictionary<string, string?> { [TelemetryConventions.EnvironmentKey] = "acc" });
        await host.StartAsync(TestContext.Current.CancellationToken);

        var attributes = host.Services.GetRequiredService<TracerProvider>().GetResource().Attributes
            .ToDictionary(attribute => attribute.Key, attribute => attribute.Value);

        Assert.Equal("servico-de-prova", attributes["service.name"]);
        Assert.Equal("acc", attributes["deployment.environment.name"]);
        Assert.Equal(TelemetryDependencyInjection.ServiceVersion(), attributes["service.version"]);
        Assert.True(attributes.ContainsKey("service.instance.id"));
    }

    [Fact]
    public async Task Without_a_platform_environment_the_host_environment_is_used()
    {
        using var host = Build(builder => builder.AddFoundationTelemetry("servico-de-prova"));
        await host.StartAsync(TestContext.Current.CancellationToken);

        var attributes = host.Services.GetRequiredService<TracerProvider>().GetResource().Attributes
            .ToDictionary(attribute => attribute.Key, attribute => attribute.Value);

        Assert.Equal(Environments.Production, attributes["deployment.environment.name"]);
    }

    [Fact]
    public async Task With_an_otlp_endpoint_the_host_starts_with_the_exporter()
    {
        using var host = Build(
            builder => builder.AddFoundationTelemetry("servico-de-prova"),
            new Dictionary<string, string?> { [TelemetryConventions.OtlpEndpointKey] = "http://127.0.0.1:4317" });

        await host.StartAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(host.Services.GetService<TracerProvider>());
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Exported_logs_do_not_repeat_the_trace_ids_in_a_scope(bool otlp)
    {
        // O builder completo, como o dos apps: é ele que liga o escopo com TraceId, SpanId e ParentId.
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
        if (otlp)
        {
            builder.Configuration[TelemetryConventions.OtlpEndpointKey] = "http://127.0.0.1:4317";
        }

        builder.AddFoundationTelemetry("servico-de-prova");
        using var host = builder.Build();

        var tracking = host.Services.GetRequiredService<IOptions<LoggerFactoryOptions>>().Value.ActivityTrackingOptions;
        Assert.Equal(otlp, tracking == ActivityTrackingOptions.None);
    }

    [Fact]
    public void A_service_name_is_required()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());

        Assert.Throws<ArgumentException>(() => builder.AddFoundationTelemetry(" "));
    }

    private static IHost Build(Action<IHostApplicationBuilder> configure, Dictionary<string, string?>? settings = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
        builder.Configuration.AddInMemoryCollection(settings ?? []);
        configure(builder);
        return builder.Build();
    }
}
