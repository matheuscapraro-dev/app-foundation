using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using Npgsql;
using Foundation.Contracts;
using Foundation.Contracts.Sample;

namespace Foundation.Messaging.Tests;

/// <summary>
/// Onde estão o NATS (com JetStream) e o Postgres dos testes. Sem as variáveis, o teste falha dizendo o que
/// falta: teste pulado em silêncio é teste que ninguém roda.
/// </summary>
internal static class TestEnvironment
{
    public static string NatsUrl => Read("FOUNDATION_TEST_NATS_URL");

    public static string Database => Read("FOUNDATION_TEST_DATABASE");

    /// <summary>O NATS com as permissões de produção (<c>nats/test-server.conf</c>), à parte do outro.</summary>
    public static string SecuredNatsUrl => Read("FOUNDATION_TEST_NATS_SECURED_URL");

    private static string Read(string name) =>
        Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"Defina {name} para rodar os testes de integração.");
}

internal static class Samples
{
    public static CloudEvent Contact(string? phone = "+5511988887777", DateTimeOffset? expiresAt = null, Guid? tenantId = null)
    {
        var data = new ContactCreatedV1(Guid.CreateVersion7(), "Contato de Teste", "teste@example.com", phone);
        return CloudEvent.Create("foundation://sample", MessageTypes.SampleContactCreatedV1, data, $"contact/{data.ContactId}", tenantId, expiresAt: expiresAt);
    }

    /// <summary>Um pedido de relatório do app de exemplo ao worker (comando).</summary>
    public static CloudEvent ReportRequest()
    {
        var data = new Foundation.Contracts.Worker.ReportGenerateV1(Guid.CreateVersion7(), "Relatório de teste");
        return CloudEvent.Create("foundation://sample", MessageTypes.WorkerReportGenerateV1, data, $"report/{data.RequestId}", expiresAt: DateTimeOffset.UtcNow.AddHours(1));
    }
}

/// <summary>
/// Um stream só deste teste (<c>T_&lt;id&gt;</c>, assuntos <c>t&lt;id&gt;.&gt;</c>), apagado no fim: os testes
/// rodam em paralelo no mesmo NATS sem se ver.
/// </summary>
internal sealed class IsolatedStream : IAsyncDisposable
{
    private IsolatedStream(NatsConnection connection, string id)
    {
        Connection = connection;
        JetStream = new NatsJSContext(connection);
        Name = $"T_{id}";
        Prefix = $"t{id}";
    }

    public NatsConnection Connection { get; }

    public NatsJSContext JetStream { get; }

    public string Name { get; }

    public string Prefix { get; }

    public string EventsFilter => $"{Prefix}.ev.>";

    public string DeadLetterPrefix => $"{Prefix}.dlq";

    public string EventSubject(CloudEvent message) => $"{Prefix}.ev.{Subjects.For(message.Type, message.Id.ToString())}";

    public static async Task<IsolatedStream> CreateAsync(CancellationToken cancellationToken)
    {
        var connection = new NatsConnection(new NatsOpts { Url = TestEnvironment.NatsUrl, Name = "foundation-messaging-tests" });
        await connection.ConnectAsync();
        var stream = new IsolatedStream(connection, Guid.NewGuid().ToString("N"));
        await stream.JetStream.CreateStreamAsync(
            new StreamConfig(stream.Name, [$"{stream.Prefix}.>"])
            {
                Storage = StreamConfigStorage.Memory,
                DuplicateWindow = TimeSpan.FromMinutes(2),
            },
            cancellationToken);
        return stream;
    }

    public async Task<long> CountAsync(string filter, CancellationToken cancellationToken)
    {
        var info = await JetStream.GetStreamAsync(Name, new StreamInfoRequest { SubjectsFilter = filter }, cancellationToken);
        return info.Info.State.Subjects?.Values.Sum() ?? 0;
    }

    /// <summary>A primeira mensagem de um assunto, esperando até ela chegar.</summary>
    public async Task<INatsJSMsg<byte[]>> WaitForAsync(string filter, CancellationToken cancellationToken)
    {
        var consumer = await JetStream.CreateOrderedConsumerAsync(Name, new NatsJSOrderedConsumerOpts { FilterSubjects = [filter] }, cancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await foreach (var message in consumer.ConsumeAsync<byte[]>(cancellationToken: timeout.Token))
        {
            return message;
        }

        throw new TimeoutException($"Nada chegou em {filter}.");
    }

    /// <summary>As primeiras <paramref name="count"/> mensagens de um assunto, na ordem do stream.</summary>
    public async Task<IReadOnlyList<byte[]>> ReadAsync(string filter, int count, CancellationToken cancellationToken)
    {
        var consumer = await JetStream.CreateOrderedConsumerAsync(Name, new NatsJSOrderedConsumerOpts { FilterSubjects = [filter] }, cancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var bodies = new List<byte[]>();
        await foreach (var message in consumer.ConsumeAsync<byte[]>(cancellationToken: timeout.Token))
        {
            bodies.Add(message.Data!);
            if (bodies.Count == count)
            {
                break;
            }
        }

        return bodies;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await JetStream.DeleteStreamAsync(Name);
        }
        finally
        {
            await Connection.DisposeAsync();
        }
    }
}

/// <summary>O que o handler de teste deve responder e o que ele viu.</summary>
internal sealed class HandlerScript
{
    public Func<ReceivedEvent, HandleResult> Respond { get; set; } = _ => HandleResult.Done;

    public Channel<ReceivedEvent> Seen { get; } = Channel.CreateUnbounded<ReceivedEvent>();

    /// <summary>O que o escopo do último handler dizia estar em curso.</summary>
    public ReceivedEvent? Current { get; set; }

    public async Task<ReceivedEvent> NextAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        return await Seen.Reader.ReadAsync(timeout.Token);
    }
}

internal sealed class ScriptedHandler(HandlerScript script, CurrentMessage current) : IMessageHandler
{
    public Task<HandleResult> HandleAsync(ReceivedEvent message, CancellationToken cancellationToken)
    {
        script.Current = current.Value;
        script.Seen.Writer.TryWrite(message);
        return Task.FromResult(script.Respond(message));
    }
}

/// <summary>Um app de mentira: a mensageria ligada como um app ligaria, apontando para o stream isolado.</summary>
internal sealed class MessagingHost : IAsyncDisposable
{
    private readonly IHost _host;

    private MessagingHost(IHost host) => _host = host;

    public IServiceProvider Services => _host.Services;

    public IEventPublisher Publisher => Services.GetRequiredService<IEventPublisher>();

    public static async Task<MessagingHost> StartAsync(
        IsolatedStream stream,
        HandlerScript? script = null,
        Action<IServiceCollection>? configure = null,
        Func<ConsumerDefinition, ConsumerDefinition>? consumer = null,
        CancellationToken cancellationToken = default)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<INatsConnection>(stream.Connection);
        builder.Services.AddFoundationMessaging(options =>
        {
            options.App = "worker";
            options.ProvisionStreams = false;
            options.DeadLetterPrefix = stream.DeadLetterPrefix;
            options.DeadLetterStream = stream.Name;
        });
        if (script is not null)
        {
            builder.Services.AddSingleton(script);
            var definition = new ConsumerDefinition("tests", stream.Name, [stream.EventsFilter])
            {
                BackOff = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100)],
                AckWait = TimeSpan.FromSeconds(10),
            };
            builder.Services.AddEventConsumer<ScriptedHandler>(consumer?.Invoke(definition) ?? definition);
        }

        configure?.Invoke(builder.Services);
        var host = builder.Build();
        await host.StartAsync(cancellationToken);
        return new MessagingHost(host);
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync();
        _host.Dispose();
    }
}

/// <summary>O banco de um app: só as tabelas da mensageria.</summary>
internal sealed class TestDb(DbContextOptions<TestDb> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddMessagingTables();
}

/// <summary>Um banco Postgres só deste teste, criado e apagado por ele.</summary>
internal sealed class IsolatedDatabase : IAsyncDisposable
{
    private readonly string _admin;

    private IsolatedDatabase(string admin, string connectionString, string name)
    {
        _admin = admin;
        ConnectionString = connectionString;
        Name = name;
    }

    public string ConnectionString { get; }

    public string Name { get; }

    public static async Task<IsolatedDatabase> CreateAsync(CancellationToken cancellationToken)
    {
        var admin = TestEnvironment.Database;
        var name = $"messaging_test_{Guid.NewGuid():N}";
        var connectionString = new NpgsqlConnectionStringBuilder(admin) { Database = name, Pooling = false }.ConnectionString;
        var database = new IsolatedDatabase(admin, connectionString, name);
        await using var db = database.Open();
        await db.Database.EnsureCreatedAsync(cancellationToken);
        return database;
    }

    public TestDb Open() => new(new DbContextOptionsBuilder<TestDb>().UseNpgsql(ConnectionString).Options);

    public async ValueTask DisposeAsync()
    {
        await using var connection = new NpgsqlConnection(_admin);
        await connection.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)", connection);
        await drop.ExecuteNonQueryAsync();
    }
}
