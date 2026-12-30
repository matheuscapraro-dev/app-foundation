using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Foundation.Messaging.Tests;

/// <summary>Outbox e inbox num Postgres de verdade (um banco por teste) e o despachante publicando no NATS.</summary>
public sealed class OutboxInboxTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Outbox_publishes_in_order_and_only_once()
    {
        await using var database = await IsolatedDatabase.CreateAsync(Token);
        await using var stream = await IsolatedStream.CreateAsync(Token);
        await using var app = await StartAsync(database, stream);
        var messages = new[] { Samples.Contact(), Samples.Contact(), Samples.Contact() };
        await using (var db = database.Open())
        {
            foreach (var message in messages)
            {
                db.AddToOutbox(message, stream.EventSubject(message), TimeProvider.System);
            }

            await db.SaveChangesAsync(Token);
        }

        var dispatcher = Dispatcher(app);
        Assert.Equal(3, await dispatcher.DispatchOnceAsync(Token));
        Assert.Equal(0, await dispatcher.DispatchOnceAsync(Token));

        var stored = await stream.ReadAsync(stream.EventsFilter, count: 3, Token);
        Assert.Equal(messages.Select(message => message.Id), stored.Select(body => CloudEvent.Parse(body).Id));
        await using var check = database.Open();
        Assert.All(await check.Set<OutboxEntry>().ToListAsync(Token), entry =>
        {
            Assert.NotNull(entry.PublishedAt);
            Assert.Null(entry.LeaseUntil);
        });
    }

    [Fact]
    public async Task Outbox_remembers_tenant_entity_and_where_the_bus_stored_the_message()
    {
        await using var database = await IsolatedDatabase.CreateAsync(Token);
        await using var stream = await IsolatedStream.CreateAsync(Token);
        await using var app = await StartAsync(database, stream);
        var tenant = Guid.CreateVersion7();
        var message = Samples.Contact(tenantId: tenant);
        await using (var db = database.Open())
        {
            db.AddToOutbox(message, stream.EventSubject(message), TimeProvider.System);
            await db.SaveChangesAsync(Token);
        }

        Assert.Equal(1, await Dispatcher(app).DispatchOnceAsync(Token));

        await using var check = database.Open();
        var entry = await check.Set<OutboxEntry>().SingleAsync(Token);
        Assert.Equal((tenant, message.Subject), (entry.TenantId, entry.Entity));
        Assert.Equal((stream.Name, 1L), (entry.Stream, entry.Sequence));
    }

    [Fact]
    public async Task Publishing_from_the_outbox_joins_the_trace_of_who_recorded_the_message()
    {
        var sends = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == MessagingTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                lock (sends)
                {
                    sends.Add(activity);
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        await using var database = await IsolatedDatabase.CreateAsync(Token);
        await using var stream = await IsolatedStream.CreateAsync(Token);
        await using var app = await StartAsync(database, stream);
        CloudEvent message;
        ActivityContext request;
        using (var origin = new Activity("request").SetIdFormat(ActivityIdFormat.W3C).Start())
        {
            request = origin.Context;
            message = Samples.Contact();
        }

        await using (var db = database.Open())
        {
            db.AddToOutbox(message, stream.EventSubject(message), TimeProvider.System);
            await db.SaveChangesAsync(Token);
        }

        Assert.Null(Activity.Current);
        Assert.Equal(1, await Dispatcher(app).DispatchOnceAsync(Token));

        Activity send;
        lock (sends)
        {
            send = Assert.Single(sends, activity => activity.OperationName == $"send {message.Type}" && Equals(activity.GetTagItem(MessagingTelemetry.Tags.MessageId), message.Id));
        }

        Assert.Equal(request.TraceId, send.TraceId);
        Assert.Equal(request.SpanId, send.ParentSpanId);
    }

    [Fact]
    public async Task Outbox_keeps_the_message_and_the_error_when_the_bus_refuses()
    {
        await using var database = await IsolatedDatabase.CreateAsync(Token);
        await using var stream = await IsolatedStream.CreateAsync(Token);
        await using var app = await StartAsync(database, stream);
        var message = Samples.Contact();
        await using (var db = database.Open())
        {
            db.AddToOutbox(message, $"nowhere{Guid.NewGuid():N}.x", TimeProvider.System);
            await db.SaveChangesAsync(Token);
        }

        Assert.Equal(0, await Dispatcher(app).DispatchOnceAsync(Token));

        await using var check = database.Open();
        var entry = await check.Set<OutboxEntry>().SingleAsync(Token);
        Assert.Null(entry.PublishedAt);
        Assert.Equal(1, entry.Attempts);
        Assert.Contains(nameof(PublishFailedException), entry.LastError, StringComparison.Ordinal);
        Assert.True(entry.NextAttemptAt > DateTimeOffset.UtcNow);
        Assert.Null(entry.LeaseUntil);
    }

    [Fact]
    public async Task Outbox_refuses_a_message_that_breaks_the_contract_in_the_operation_that_made_it()
    {
        await using var database = await IsolatedDatabase.CreateAsync(Token);
        await using var db = database.Open();
        var message = Samples.Contact(phone: "abc");

        Assert.Throws<ContractViolationException>(() => db.AddToOutbox(message, "x.y", TimeProvider.System));
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task Inbox_lets_each_consumer_process_a_message_once()
    {
        await using var database = await IsolatedDatabase.CreateAsync(Token);
        var message = Samples.Contact();
        var received = new ReceivedEvent(message, "s", 1, "worker-contacts");

        await using (var db = database.Open())
        {
            Assert.True(await db.TryClaimInboxAsync(received, TimeProvider.System, Token));
            await db.SaveChangesAsync(Token);
        }

        await using (var db = database.Open())
        {
            var stored = await db.Set<InboxEntry>().SingleAsync(Token);
            Assert.Equal((message.Source, message.Subject, "s"), (stored.Source, stored.Entity, stored.Subject));
            Assert.Equal(message.Time, stored.EventTime!.Value, TimeSpan.FromMilliseconds(1));
            Assert.False(await db.TryClaimInboxAsync(received, TimeProvider.System, Token));
            Assert.True(await db.TryClaimInboxAsync(received with { Consumer = "worker-audit" }, TimeProvider.System, Token));
        }
    }

    [Fact]
    public async Task Concurrent_processing_of_the_same_message_is_recognized_as_duplicate()
    {
        await using var database = await IsolatedDatabase.CreateAsync(Token);
        var received = new ReceivedEvent(Samples.Contact(), "s", 1, "worker-contacts");
        await using var first = database.Open();
        await using var second = database.Open();

        Assert.True(await first.TryClaimInboxAsync(received, TimeProvider.System, Token));
        Assert.True(await second.TryClaimInboxAsync(received, TimeProvider.System, Token));
        await first.SaveChangesAsync(Token);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync(Token));

        Assert.True(MessagingPersistence.IsDuplicateInboxInsert(error));
    }

    [Fact]
    public void Outbox_dispatcher_is_registered_as_a_background_service()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<NATS.Client.Core.INatsConnection>(new NATS.Client.Core.NatsConnection());
        services.AddFoundationMessaging(options => options.App = "worker");
        services.AddDbContext<TestDb>(options => options.UseNpgsql("Host=localhost"));
        services.AddOutboxDispatcher<TestDb>();
        using var provider = services.BuildServiceProvider();

        Assert.Single(provider.GetServices<IHostedService>().OfType<OutboxDispatcher<TestDb>>());
    }

    private static Task<MessagingHost> StartAsync(IsolatedDatabase database, IsolatedStream stream) =>
        MessagingHost.StartAsync(
            stream,
            configure: services =>
            {
                services.AddDbContext<TestDb>(options => options.UseNpgsql(database.ConnectionString));
                services.AddOptions<OutboxOptions>();
            },
            cancellationToken: Token);

    // Fora do host: o teste conduz as rodadas, sem disputar com o laço em segundo plano.
    private static OutboxDispatcher<TestDb> Dispatcher(MessagingHost app) =>
        ActivatorUtilities.CreateInstance<OutboxDispatcher<TestDb>>(app.Services);
}
