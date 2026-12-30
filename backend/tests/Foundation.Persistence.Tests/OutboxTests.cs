using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Foundation.Application;

namespace Foundation.Persistence.Tests;

/// <summary>
/// Os eventos de domínio: gravados na outbox na mesma transação e entregues pelo processador, acordado
/// pelo NOTIFY do gatilho (o intervalo de consulta das provas é de um minuto, maior que a espera).
/// </summary>
public sealed class OutboxTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<Guid> NewCompanyAsync()
    {
        var id = Guid.CreateVersion7();
        await using var db = database.CreateContext(new TenantContext());
        db.Companies.Add(new Company(id, $"Empresa {id:N}"));
        await db.SaveChangesAsync(Ct);
        return id;
    }

    private static TenantContext Tenant(Guid id)
    {
        var tenant = new TenantContext();
        tenant.Set(id);
        return tenant;
    }

    [Fact]
    public async Task Saving_writes_the_events_in_order_with_the_company_and_clears_the_aggregate()
    {
        var company = await NewCompanyAsync();
        var order = Order.Place("O-1");
        order.Rename("O-2");

        await using (var db = database.CreateContext(Tenant(company)))
        {
            db.Orders.Add(order);
            await db.SaveChangesAsync(Ct);
        }

        Assert.Empty(order.DomainEvents);
        await using var read = database.CreateContext(new TenantContext());
        var messages = await read.OutboxMessages.Where(message => message.TenantId == company).OrderBy(message => message.OccurredAt).ToListAsync(Ct);
        Assert.Equal(["order.placed", "order.renamed"], messages.Select(message => message.Type));
        Assert.True(messages[0].OccurredAt < messages[1].OccurredAt);
        Assert.Equal("O-1", JsonSerializer.Deserialize<OrderPlaced>(messages[0].Content, JsonSerializerOptions.Web)!.Number);
    }

    [Fact]
    public async Task A_failed_save_writes_no_event()
    {
        await using var db = database.CreateContext(new TenantContext());
        var before = await db.OutboxMessages.CountAsync(Ct);
        db.Orders.Add(Order.Place("sem empresa"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));

        await using var read = database.CreateContext(new TenantContext());
        Assert.Equal(before, await read.OutboxMessages.CountAsync(Ct));
    }

    [Fact]
    public async Task The_processor_delivers_each_event_in_the_company_scope_as_soon_as_the_database_notifies()
    {
        var company = await NewCompanyAsync();
        using var host = await StartHostAsync();
        var sink = host.Services.GetRequiredService<Sink>();

        await PlaceAsync(company, "N-1");
        var first = await sink.WaitAsync("N-1", Patience);
        Assert.Equal(company, first.TenantId);

        // Depois da primeira entrega o processador está esperando: só o aviso do banco o acorda a tempo.
        await PlaceAsync(company, "N-2");
        await sink.WaitAsync("N-2", Patience);

        // Quem recebe avisa antes de o processador confirmar a gravação: espera a confirmação, com o mesmo prazo.
        await using var read = database.CreateContext(new TenantContext());
        var deadline = DateTime.UtcNow + Patience;
        while (await read.OutboxMessages.AnyAsync(message => message.TenantId == company && message.ProcessedAt == null, Ct))
        {
            Assert.True(DateTime.UtcNow < deadline, "O evento foi entregue e não ficou marcado como processado.");
            await Task.Delay(50, Ct);
        }

        await host.StopAsync(Ct);
    }

    [Fact]
    public async Task Who_caused_the_event_travels_with_it_to_the_handler()
    {
        var company = await NewCompanyAsync();
        using var host = await StartHostAsync();
        var sink = host.Services.GetRequiredService<Sink>();
        var person = Guid.CreateVersion7();
        var agent = new ActorScope([]);

        // Uma pessoa na tela: basta o ICurrentActor.
        await using (var db = database.CreateContext(Tenant(company), new TestActor { UserId = person }))
        {
            db.Orders.Add(Order.Place("A-pessoa"));
            await db.SaveChangesAsync(Ct);
        }

        // Um agente a pedido dela: o escopo diz o tipo e por onde veio.
        using (agent.Assume(new ActorStamp(ActorKinds.Agent, person, Origin: "Agente")))
        await using (var db = database.CreateContext(Tenant(company), new TestActor { UserId = person }, actors: agent))
        {
            db.Orders.Add(Order.Place("A-agente"));
            await db.SaveChangesAsync(Ct);
        }

        // Trabalho do sistema: ninguém.
        await PlaceAsync(company, "A-sistema");

        // A reação ao que a pessoa fez é do sistema, com ela como causa; a do agente segue em nome dele.
        Assert.Equal(new ActorStamp(ActorKinds.System, person), (await sink.WaitAsync("A-pessoa", Patience)).Actor);
        Assert.Equal(new ActorStamp(ActorKinds.Agent, person, Origin: "Agente"), (await sink.WaitAsync("A-agente", Patience)).Actor);
        Assert.Null((await sink.WaitAsync("A-sistema", Patience)).Actor);
        await host.StopAsync(Ct);
    }

    [Fact]
    public async Task A_failing_handler_leaves_the_event_for_a_later_attempt_with_the_error()
    {
        var company = await NewCompanyAsync();
        using var host = await StartHostAsync();
        var sink = host.Services.GetRequiredService<Sink>();

        await PlaceAsync(company, Sink.Failing);
        await PlaceAsync(company, "F-ok");
        await sink.WaitAsync("F-ok", Patience);

        await using var read = database.CreateContext(new TenantContext());
        var failed = await PollAsync(async () => await read.OutboxMessages.AsNoTracking()
            .Where(message => message.TenantId == company && message.Attempts > 0)
            .SingleOrDefaultAsync(Ct));
        Assert.Null(failed.ProcessedAt);
        Assert.Contains("recusado", failed.Error, StringComparison.Ordinal);
        Assert.NotNull(failed.NextAttemptAt);
        await host.StopAsync(Ct);
    }

    private async Task PlaceAsync(Guid company, string number)
    {
        await using var db = database.CreateContext(Tenant(company));
        db.Orders.Add(Order.Place(number));
        await db.SaveChangesAsync(Ct);
    }

    private static async Task<T> PollAsync<T>(Func<Task<T?>> read)
        where T : class
    {
        var deadline = DateTime.UtcNow + Patience;
        while (true)
        {
            if (await read() is { } value)
            {
                return value;
            }

            Assert.True(DateTime.UtcNow < deadline, "não aconteceu a tempo");
            await Task.Delay(100, Ct);
        }
    }

    private async Task<IHost> StartHostAsync()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["ConnectionStrings:Database"] = database.ConnectionString;
        builder.Services.AddSingleton(PostgresDatabase.Events);
        builder.Services.AddFoundationPersistence(listener => listener.ApplicationName = "persistence-tests");
        builder.Services.AddDomainEventOutbox(typeof(OrderPlaced).Assembly);
        builder.Services.AddDomainEventProcessing<TestDbContext>(outbox =>
        {
            outbox.NotificationChannel = TestDbContext.OutboxChannel;
            outbox.PollingInterval = TimeSpan.FromMinutes(1);
            outbox.BatchSize = 1;
        });
        builder.Services.AddScoped<ICurrentActor, TestActor>();
        builder.Services.AddDbContext<TestDbContext>((provider, options) => options
            .UseFoundationNpgsql(database.ConnectionString)
            .AddInterceptors(
                provider.GetRequiredService<EntityStampingInterceptor>(),
                provider.GetRequiredService<DomainEventOutboxInterceptor>()));
        builder.Services.AddSingleton<Sink>();
        builder.Services.AddScoped<IDomainEventHandler<OrderPlaced>, RecordingHandler>();

        var host = builder.Build();
        await host.StartAsync(Ct);
        return host;
    }

    public sealed record Delivery(string Number, Guid? TenantId, ActorStamp? Actor = null);

    public sealed class Sink
    {
        public const string Failing = "falha";

        private readonly ConcurrentDictionary<string, TaskCompletionSource<Delivery>> _deliveries = new();

        public void Record(Delivery delivery) => Slot(delivery.Number).TrySetResult(delivery);

        public async Task<Delivery> WaitAsync(string number, TimeSpan timeout) =>
            await Slot(number).Task.WaitAsync(timeout, Ct);

        private TaskCompletionSource<Delivery> Slot(string number) =>
            _deliveries.GetOrAdd(number, _ => new TaskCompletionSource<Delivery>(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    public sealed class RecordingHandler(Sink sink, ITenantContext tenant, ActorScope actors) : IDomainEventHandler<OrderPlaced>
    {
        public Task Handle(OrderPlaced domainEvent, CancellationToken cancellationToken)
        {
            if (domainEvent.Number == Sink.Failing)
            {
                throw new InvalidOperationException("recusado pela prova");
            }

            sink.Record(new Delivery(domainEvent.Number, tenant.TenantId, actors.Current));
            return Task.CompletedTask;
        }
    }
}
