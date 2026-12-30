using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using Foundation.Contracts;

namespace Foundation.Messaging.Tests;

/// <summary>
/// As permissões de <c>nats/permissions.conf</c> num NATS de verdade (<c>nats/test-server.conf</c>), com os
/// streams reais do catálogo: cada app faz o que precisa e só isso. Um teste só, em sequência, porque os
/// streams têm nome fixo.
/// </summary>
public sealed class SecuredBusTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_app_does_what_the_catalog_allows_and_nothing_else()
    {
        await using var admin = await ConnectAsync("admin");
        await ResetAsync(admin);

        // Sample: cria o stream SAMPLE e a fila de falhas, publica o contato e não publica no domínio do worker.
        await using var sample = await AppHost.StartAsync("sample", Token);
        var contact = Samples.Contact();
        var receipt = await sample.Publisher.PublishAsync(contact, Subjects.For(contact.Type, contact.Subject!.Split('/')[1]), Token);
        Assert.Equal("SAMPLE", receipt.Stream);
        await Assert.ThrowsAsync<PublishFailedException>(() =>
            sample.Publisher.PublishAsync(contact, "foundation.integration.delivery.succeeded.v1.x", Token));

        // Worker: lê pelo consumidor declarado e confirma; a recusa vai para a fila de falhas dele.
        var script = new HandlerScript { Respond = received => received.Delivery > 0 && received.Message.Id == contact.Id ? HandleResult.Done : HandleResult.Reject("recusado no teste") };
        await using var worker = await AppHost.StartAsync("worker", Token, services =>
        {
            services.AddSingleton(script);
            services.AddEventConsumer<ScriptedHandler>(new ConsumerDefinition("worker-deliveries-sample", "SAMPLE", [Subjects.AllOf(MessageTypes.SampleContactCreatedV1)]));
        });
        Assert.Equal(contact.Id, (await script.NextAsync(Token)).Message.Id);
        var other = Samples.Contact();
        await sample.Publisher.PublishAsync(other, Subjects.For(other.Type, other.Subject!.Split('/')[1]), Token);
        Assert.Equal(other.Id, (await script.NextAsync(Token)).Message.Id);

        // Pedido ao worker (comando): o Sample publica só no assunto com o nome dele, e o pedido cai na fila de
        // trabalho do worker; em nome de outro app, o NATS recusa.
        var ask = Samples.ReportRequest();
        Assert.Equal("WORKER_CMD", (await sample.Publisher.PublishAsync(ask, Subjects.For(ask.Type, "sample"), Token)).Stream);
        await Assert.ThrowsAsync<PublishFailedException>(() => sample.Publisher.PublishAsync(ask, Subjects.For(ask.Type, "worker"), Token));
        await Assert.ThrowsAsync<PublishFailedException>(() =>
            sample.Publisher.PublishAsync(ask, Subjects.For(MessageTypes.WorkerReportGeneratedV1, "123"), Token));

        // Quem publica vê quem leu e o que foi para a fila de falhas de quem consome.
        var inspector = sample.Services.GetRequiredService<BusInspector>();
        await WaitUntilAsync(async () => (await inspector.ConsumersAsync("SAMPLE", Token)).SingleOrDefault()?.AckFloor >= receipt.Sequence + 1);
        var consumer = Assert.Single(await inspector.ConsumersAsync("SAMPLE", Token));
        Assert.Equal(("worker-deliveries-sample", "worker"), (consumer.Name, consumer.App));
        Assert.Equal(ReadState.Read, consumer.StateOf(receipt.Sequence));
        await WaitUntilAsync(async () => (await inspector.DeadLettersAsync(["foundation.sample.>"], Token)).Count == 1);
        Assert.Equal([new DeadLetterCount("worker", MessageTypes.SampleContactCreatedV1, 1)], await inspector.DeadLettersAsync(["foundation.sample.>"], Token));

        // O worker lê a própria fila de falhas; o Sample não vê nada na dele.
        Assert.Equal(1, await worker.Services.GetRequiredService<DeadLetterStore>().CountAsync(Token));
        Assert.Equal(0, (await sample.Services.GetRequiredService<DeadLetterStore>().ListAsync(DateTimeOffset.UtcNow.AddHours(-1), 10, Token)).Total);

        // A fila do worker guarda o corpo das mensagens: o Sample não lista nem abre por sequência.
        var sampleDlq = new NatsJSContext(sample.Connection);
        await Assert.ThrowsAnyAsync<Exception>(() => sampleDlq.CreateOrUpdateConsumerAsync(
            "DLQ",
            new ConsumerConfig("sample-espia") { FilterSubject = "foundation.dlq.worker.>" },
            Token).AsTask());
        await Assert.ThrowsAnyAsync<Exception>(async () =>
            await (await sampleDlq.GetStreamAsync("DLQ", cancellationToken: Token)).GetAsync(new StreamMsgGetRequest { Seq = 1 }, Token));

        // Fora do catálogo, nada: outro consumidor, consumir o que é de outro app, mexer no stream alheio.
        var workerJetStream = new NatsJSContext(worker.Connection);
        await Assert.ThrowsAnyAsync<Exception>(() =>
            workerJetStream.CreateOrUpdateConsumerAsync("SAMPLE", new ConsumerConfig("worker-inventado") { DurableName = "worker-inventado" }, Token).AsTask());
        await Assert.ThrowsAnyAsync<Exception>(() =>
            workerJetStream.UpdateStreamAsync(new StreamConfig("SAMPLE", ["foundation.>"]), Token).AsTask());
        var sampleJetStream = new NatsJSContext(sample.Connection);
        await Assert.ThrowsAnyAsync<Exception>(() =>
            sampleJetStream.CreateOrUpdateConsumerAsync("SAMPLE", new ConsumerConfig("worker-deliveries-sample") { DurableName = "worker-deliveries-sample" }, Token).AsTask());
        await Assert.ThrowsAnyAsync<Exception>(() => sampleJetStream.GetStreamAsync("INTEGRATION", cancellationToken: Token).AsTask());

        await ResetAsync(admin);
    }

    private static async Task<NatsConnection> ConnectAsync(string user)
    {
        var connection = new NatsConnection(new NatsOpts
        {
            Url = TestEnvironment.SecuredNatsUrl,
            Name = $"foundation-permission-tests-{user}",
            AuthOpts = NatsAuthOpts.Default with { Username = user, Password = "test" },
            RequestTimeout = TimeSpan.FromSeconds(2),
            LoggerFactory = Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance,
        });
        await connection.ConnectAsync();
        return connection;
    }

    private static async Task ResetAsync(NatsConnection admin)
    {
        var jetStream = new NatsJSContext(admin);
        foreach (var stream in ContractCatalog.Streams)
        {
            try
            {
                await jetStream.DeleteStreamAsync(stream.Name, Token);
            }
            catch (NatsJSApiException exception) when (exception.Error.Code == 404)
            {
            }
        }
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (!await condition())
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                throw new TimeoutException("A condição não se cumpriu em 15 s.");
            }

            await Task.Delay(100, Token);
        }
    }

    /// <summary>Um app como em produção: o usuário dele no NATS, os streams do catálogo criados na subida.</summary>
    private sealed class AppHost : IAsyncDisposable
    {
        private readonly IHost _host;

        private AppHost(IHost host, NatsConnection connection)
        {
            _host = host;
            Connection = connection;
        }

        public NatsConnection Connection { get; }

        public IServiceProvider Services => _host.Services;

        public IEventPublisher Publisher => Services.GetRequiredService<IEventPublisher>();

        public static async Task<AppHost> StartAsync(string app, CancellationToken cancellationToken, Action<IServiceCollection>? configure = null)
        {
            var connection = await ConnectAsync(app);
            var builder = Host.CreateApplicationBuilder();
            builder.Logging.ClearProviders();
            builder.Services.AddSingleton<INatsConnection>(connection);
            builder.Services.AddFoundationMessaging(options => options.App = app);
            configure?.Invoke(builder.Services);
            var host = builder.Build();
            await host.StartAsync(cancellationToken);
            await host.Services.GetRequiredService<StreamReadiness>().Ready.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            return new AppHost(host, connection);
        }

        public async ValueTask DisposeAsync()
        {
            await _host.StopAsync();
            _host.Dispose();
            await Connection.DisposeAsync();
        }
    }
}
