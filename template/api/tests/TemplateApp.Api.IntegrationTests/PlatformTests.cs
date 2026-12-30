using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace TemplateApp.Api.IntegrationTests;

/// <summary>O contrato com o servidor da plataforma: saúde, cabeçalhos de segurança e o worker de pé.</summary>
public class PlatformTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ready_answers_200_once_the_database_is_up()
    {
        using var http = factory.CreateClient();

        var response = await http.GetAsync("/health/ready", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Every_answer_carries_the_security_headers()
    {
        using var http = factory.CreateClient();

        var response = await http.GetAsync("/api/v1/auth/options", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task The_worker_starts_with_the_same_layers_and_configuration()
    {
        using var worker = Worker.WorkerHost.Build([], builder =>
        {
            builder.Configuration["ConnectionStrings:Database"] = factory.Services
                .GetRequiredService<IConfiguration>()["ConnectionStrings:Database"];
            builder.Configuration["Outbox:Enabled"] = "false";
            factory.UseTestDoubles(builder.Services);
        });

        await worker.StartAsync(Ct);
        await worker.StopAsync(Ct);
    }
}
