using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using NATS.Client.JetStream;
using Foundation.Messaging;
using TemplateApp.Infrastructure.Persistence;

namespace TemplateApp.Infrastructure.Bus;

/// <summary>A conexão do app com o NATS (<c>Nats__*</c> no ambiente).</summary>
public sealed class NatsOptions
{
    public const string SectionName = "Nats";

    /// <summary>Ex.: <c>nats://nats:4222</c>. Vazio: o app roda sem barramento.</summary>
    public string? Url { get; init; }

    /// <summary>O usuário do app no NATS (as permissões dele saem de <c>backend/nats/permissions.conf</c>).</summary>
    public string? Username { get; init; }

    public string? Password { get; init; }

    [Range(typeof(TimeSpan), "00:00:01", "00:01:00")]
    public TimeSpan HealthCheckTimeout { get; init; } = TimeSpan.FromSeconds(5);
}

/// <summary>
/// O barramento (NATS JetStream, pelo Foundation.Messaging): os fatos do app saem pela outbox, na mesma
/// transação do dado, e chegam aos outros serviços. Sem <c>Nats:Url</c>, nada disso liga. Evento novo entra
/// com o contrato no Foundation.Contracts e a permissão do assunto no catálogo.
/// </summary>
public static class BusSetup
{
    /// <summary>O id do app no barramento: o <c>source</c> das mensagens e o fim dos assuntos dele.</summary>
    public const string App = "templateapp";

    public const string HealthCheckName = "nats";

    public static bool Enabled(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration[$"{NatsOptions.SectionName}:Url"]);

    /// <summary>
    /// Em todo processo com barramento: a mensageria e a conexão. O NATS fora não tira o app do ar:
    /// tudo espera na outbox.
    /// </summary>
    public static IServiceCollection AddBus(this IServiceCollection services, IConfiguration configuration, string dependenciesTag)
    {
        if (!Enabled(configuration))
        {
            return services;
        }

        services.AddFoundationMessaging(options =>
        {
            configuration.GetSection(MessagingOptions.SectionName).Bind(options);
            options.App = App;

            // Os streams são garantidos por quem publica e lê: o worker.
            options.ProvisionStreams = false;
        });
        services.AddOptions<NatsOptions>()
            .BindConfiguration(NatsOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<INatsConnection>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<NatsOptions>>().Value;
            return new NatsConnection(NatsOpts.Default with
            {
                Url = options.Url!,
                Name = $"{App}-{AppDomain.CurrentDomain.FriendlyName.ToLowerInvariant()}",
                LoggerFactory = provider.GetRequiredService<ILoggerFactory>(),
                AuthOpts = NatsAuthOpts.Default with { Username = options.Username, Password = options.Password },
            });
        });
        services.AddHealthChecks().AddCheck<NatsHealthCheck>(HealthCheckName, tags: [dependenciesTag]);
        return services;
    }

    /// <summary>
    /// No worker: os streams garantidos na subida, o despachante da outbox e os consumidores do app
    /// (<c>services.AddEventConsumer</c>).
    /// </summary>
    public static IServiceCollection AddBusWork(this IServiceCollection services, IConfiguration configuration)
    {
        if (!Enabled(configuration))
        {
            return services;
        }

        services.PostConfigure<MessagingOptions>(options =>
            options.ProvisionStreams = configuration.GetValue($"{MessagingOptions.SectionName}:ProvisionStreams", true));
        services.AddOutboxDispatcher<AppDbContext>(options => configuration.GetSection($"{MessagingOptions.SectionName}:Outbox").Bind(options));
        return services;
    }
}

/// <summary>Pronto quando o NATS responde e o JetStream está ligado na conta do app.</summary>
internal sealed class NatsHealthCheck(INatsConnection connection, IOptions<NatsOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Value.HealthCheckTimeout);

        try
        {
            await connection.ConnectAsync().AsTask().WaitAsync(timeout.Token);
            var roundTrip = await connection.PingAsync(timeout.Token);
            await new NatsJSContext(connection).GetAccountInfoAsync(timeout.Token);
            return HealthCheckResult.Healthy($"NATS e JetStream respondendo ({roundTrip.TotalMilliseconds:0} ms).");
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("NATS ou JetStream inacessível.", exception);
        }
    }
}
