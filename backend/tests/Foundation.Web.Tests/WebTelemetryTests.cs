using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Foundation.Observability;

namespace Foundation.Web.Tests;

/// <summary>
/// As requisições viram traces, menos as rotas de saúde e as que o app tirar. O ASP.NET é ouvido no
/// processo inteiro (outras provas também fazem requisições), então cada requisição daqui chega com um
/// trace próprio (<c>traceparent</c>) e só os desses traces contam.
/// </summary>
public class WebTelemetryTests
{
    [Fact]
    public async Task Requests_are_traced_except_health_checks_and_the_paths_the_app_excludes()
    {
        List<Activity> exported = [];
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.AddFoundationTelemetry("api-de-prova")
            .WithFoundationWebTelemetry("/stream")
            .WithTracing(tracing => tracing.AddInMemoryExporter(exported));
        builder.Services.AddHealthChecks();
        builder.Services.AddRouting();

        await using var app = builder.Build();
        app.MapHealthChecks("/health/live");
        app.MapGet("/stream/events", () => "ok");
        app.MapGet("/orders", () => "ok");
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

        var orders = await SendTracedAsync(client, "/orders");
        var health = await SendTracedAsync(client, "/health/live");
        var stream = await SendTracedAsync(client, "/stream/events");
        // O span do servidor fecha depois de a resposta sair: parar o app espera as requisições terminarem.
        await app.StopAsync(TestContext.Current.CancellationToken);

        var traced = exported.Where(activity => activity.Kind == ActivityKind.Server).Select(activity => activity.TraceId).ToArray();
        Assert.Contains(orders, traced);
        Assert.DoesNotContain(health, traced);
        Assert.DoesNotContain(stream, traced);
    }

    private static async Task<ActivityTraceId> SendTracedAsync(HttpClient client, string path)
    {
        var traceId = ActivityTraceId.CreateRandom();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode}");
        return traceId;
    }
}
