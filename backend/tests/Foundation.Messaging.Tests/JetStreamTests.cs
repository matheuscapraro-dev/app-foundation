using Microsoft.Extensions.DependencyInjection;
using System.Text;
using NATS.Client.JetStream.Models;
using Foundation.Contracts;

namespace Foundation.Messaging.Tests;

/// <summary>Publicador e consumidor contra um NATS de verdade, cada teste no seu stream.</summary>
public sealed class JetStreamTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Published_message_reaches_the_handler_once_and_is_acknowledged()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var script = new HandlerScript();
        await using var app = await MessagingHost.StartAsync(stream, script, cancellationToken: Token);
        var message = Samples.Contact();

        var receipt = await app.Publisher.PublishAsync(message, stream.EventSubject(message), Token);
        var received = await script.NextAsync(Token);

        Assert.Equal(stream.Name, receipt.Stream);
        Assert.False(receipt.Duplicate);
        Assert.Equal(message.Id, received.Message.Id);
        Assert.Equal(1, received.Delivery);
        Assert.Equal("tests", received.Consumer);
        // Quem grava longe do handler também sabe qual mensagem está em curso.
        Assert.Same(received, script.Current);
        await WaitUntilAsync(async () => (await stream.JetStream.GetConsumerAsync(stream.Name, "tests", Token)).Info.NumAckPending == 0);
        Assert.False(script.Seen.Reader.TryRead(out _));
    }

    [Fact]
    public async Task Publishing_the_same_message_again_is_not_stored_twice()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        await using var app = await MessagingHost.StartAsync(stream, cancellationToken: Token);
        var message = Samples.Contact();

        var first = await app.Publisher.PublishAsync(message, stream.EventSubject(message), Token);
        var second = await app.Publisher.PublishAsync(message, stream.EventSubject(message), Token);

        Assert.True(second.Duplicate);
        Assert.Equal(first.Sequence, second.Sequence);
        Assert.Equal(1, await stream.CountAsync(stream.EventsFilter, Token));
    }

    [Fact]
    public async Task Message_that_breaks_the_contract_is_refused_before_reaching_the_bus()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        await using var app = await MessagingHost.StartAsync(stream, cancellationToken: Token);
        var message = Samples.Contact(phone: "11 98888-7777");

        var error = await Assert.ThrowsAsync<ContractViolationException>(() => app.Publisher.PublishAsync(message, stream.EventSubject(message), Token));

        Assert.Contains(error.Violations, violation => violation.Location == "/data/phone");
        Assert.Equal(0, await stream.CountAsync(stream.EventsFilter, Token));
    }

    [Fact]
    public async Task Publishing_where_no_stream_listens_fails_loudly()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        await using var app = await MessagingHost.StartAsync(stream, cancellationToken: Token);
        var message = Samples.Contact();

        await Assert.ThrowsAsync<PublishFailedException>(() => app.Publisher.PublishAsync(message, $"nowhere{Guid.NewGuid():N}.x", Token));
    }

    [Fact]
    public async Task Passing_failure_is_delivered_again()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var script = new HandlerScript { Respond = received => received.Delivery == 1 ? HandleResult.Retry("fora do ar") : HandleResult.Done };
        await using var app = await MessagingHost.StartAsync(stream, script, cancellationToken: Token);
        var message = Samples.Contact();

        await app.Publisher.PublishAsync(message, stream.EventSubject(message), Token);

        Assert.Equal(1, (await script.NextAsync(Token)).Delivery);
        Assert.Equal(2, (await script.NextAsync(Token)).Delivery);
        Assert.Equal(0, await stream.CountAsync($"{stream.DeadLetterPrefix}.>", Token));
    }

    [Fact]
    public async Task Handler_exception_counts_as_a_passing_failure()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var script = new HandlerScript
        {
            Respond = received => received.Delivery == 1 ? throw new InvalidOperationException("bug") : HandleResult.Done,
        };
        await using var app = await MessagingHost.StartAsync(stream, script, cancellationToken: Token);
        var message = Samples.Contact();

        await app.Publisher.PublishAsync(message, stream.EventSubject(message), Token);

        Assert.Equal(1, (await script.NextAsync(Token)).Delivery);
        Assert.Equal(2, (await script.NextAsync(Token)).Delivery);
    }

    [Fact]
    public async Task Exhausted_retries_go_to_the_dead_letter_queue_with_the_reason()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var script = new HandlerScript { Respond = _ => HandleResult.Retry("destino fora do ar") };
        await using var app = await MessagingHost.StartAsync(stream, script, cancellationToken: Token);
        var message = Samples.Contact();

        await app.Publisher.PublishAsync(message, stream.EventSubject(message), Token);
        var dead = await stream.WaitForAsync($"{stream.DeadLetterPrefix}.worker.{message.Type}", Token);

        Assert.Equal(3, script.Seen.Reader.Count);
        Assert.Equal("3", dead.Headers?[MessageHeaders.DeadLetterDeliveries].ToString());
        Assert.Contains("destino fora do ar", MessageHeaders.DecodeText(dead.Headers![MessageHeaders.DeadLetterReason].ToString()), StringComparison.Ordinal);
        Assert.Equal(stream.EventSubject(message), dead.Headers?[MessageHeaders.DeadLetterOriginalSubject].ToString());
        Assert.Equal(message.Id, CloudEvent.Parse(dead.Data).Id);
    }

    [Fact]
    public async Task Rejected_message_goes_straight_to_the_dead_letter_queue()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var script = new HandlerScript { Respond = _ => HandleResult.Reject("sem mapeamento") };
        await using var app = await MessagingHost.StartAsync(stream, script, cancellationToken: Token);
        var message = Samples.Contact();

        await app.Publisher.PublishAsync(message, stream.EventSubject(message), Token);
        var dead = await stream.WaitForAsync($"{stream.DeadLetterPrefix}.>", Token);

        Assert.Equal("1", dead.Headers?[MessageHeaders.DeadLetterDeliveries].ToString());
        Assert.Equal("sem mapeamento", MessageHeaders.DecodeText(dead.Headers![MessageHeaders.DeadLetterReason].ToString()));
        Assert.Equal(1, script.Seen.Reader.Count);
    }

    [Fact]
    public async Task Expired_command_is_not_executed()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var script = new HandlerScript();
        await using var app = await MessagingHost.StartAsync(stream, script, cancellationToken: Token);
        var message = Samples.Contact(expiresAt: DateTimeOffset.UtcNow.AddSeconds(-1));

        await app.Publisher.PublishAsync(message, stream.EventSubject(message), Token);
        var dead = await stream.WaitForAsync($"{stream.DeadLetterPrefix}.>", Token);

        Assert.Contains("vencido", MessageHeaders.DecodeText(dead.Headers![MessageHeaders.DeadLetterReason].ToString()), StringComparison.Ordinal);
        Assert.Equal(0, script.Seen.Reader.Count);
    }

    [Fact]
    public async Task Unreadable_message_goes_to_the_dead_letter_queue_untouched()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var script = new HandlerScript();
        await using var app = await MessagingHost.StartAsync(stream, script, cancellationToken: Token);
        var body = Encoding.UTF8.GetBytes("isto não é um envelope");

        var ack = await stream.JetStream.PublishAsync($"{stream.Prefix}.ev.lixo", body, cancellationToken: Token);
        Assert.Null(ack.Error);
        var dead = await stream.WaitForAsync($"{stream.DeadLetterPrefix}.worker.unreadable", Token);

        Assert.Equal(body, dead.Data);
        Assert.Equal(0, script.Seen.Reader.Count);
    }

    [Fact]
    public async Task Consumer_can_start_with_new_messages_only_and_vanish_when_idle()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var old = Samples.Contact();
        var oldAck = await stream.JetStream.PublishAsync(stream.EventSubject(old), old.ToJsonBytes(), cancellationToken: Token);
        Assert.Null(oldAck.Error);
        var script = new HandlerScript();
        await using var app = await MessagingHost.StartAsync(
            stream,
            script,
            consumer: definition => definition with { StartWithNewMessages = true, InactiveThreshold = TimeSpan.FromMinutes(1) },
            cancellationToken: Token);
        await WaitUntilAsync(async () =>
        {
            try
            {
                return (await stream.JetStream.GetConsumerAsync(stream.Name, "tests", Token)).Info.Config.InactiveThreshold == TimeSpan.FromMinutes(1);
            }
            catch (NATS.Client.JetStream.NatsJSApiException)
            {
                return false;
            }
        });
        var fresh = Samples.Contact();

        await app.Publisher.PublishAsync(fresh, stream.EventSubject(fresh), Token);

        Assert.Equal(fresh.Id, (await script.NextAsync(Token)).Message.Id);
        Assert.False(script.Seen.Reader.TryRead(out _));
    }

    [Fact]
    public async Task The_inspector_reports_stream_size_and_consumer_lag()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var script = new HandlerScript();
        await using var app = await MessagingHost.StartAsync(stream, script, cancellationToken: Token);
        var message = Samples.Contact();
        await app.Publisher.PublishAsync(message, stream.EventSubject(message), Token);
        await script.NextAsync(Token);
        var inspector = app.Services.GetRequiredService<BusInspector>();

        await WaitUntilAsync(async () => (await inspector.ConsumerAsync(stream.Name, "tests", Token))?.AckPending == 0);
        var consumer = (await inspector.ConsumerAsync(stream.Name, "tests", Token))!;
        var status = (await inspector.StreamAsync(stream.Name, Token))!;

        Assert.Equal((0UL, 1UL), (consumer.Pending, consumer.Delivered));
        Assert.Equal(1, status.Messages);
        Assert.NotNull(status.LastAt);
        Assert.Null(await inspector.ConsumerAsync(stream.Name, "nao-existe", Token));
        Assert.Null(await inspector.StreamAsync($"NAO_EXISTE_{Guid.NewGuid():N}", Token));
    }

    [Fact]
    public async Task The_inspector_tells_who_read_a_message_and_what_went_to_the_dead_letter_queue()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var rejectedIds = new HashSet<Guid>();
        var script = new HandlerScript { Respond = received => rejectedIds.Contains(received.Message.Id) ? HandleResult.Reject("recusado no teste") : HandleResult.Done };
        await using var app = await MessagingHost.StartAsync(stream, script, cancellationToken: Token);
        var inspector = app.Services.GetRequiredService<BusInspector>();
        var message = Samples.Contact();
        var receipt = await app.Publisher.PublishAsync(message, stream.EventSubject(message), Token);
        await script.NextAsync(Token);

        await WaitUntilAsync(async () => (await inspector.ConsumersAsync(stream.Name, Token)).SingleOrDefault()?.AckFloor >= receipt.Sequence);
        var consumer = Assert.Single(await inspector.ConsumersAsync(stream.Name, Token));

        Assert.Equal(("tests", stream.Name, "tests"), (consumer.Name, consumer.Stream, consumer.App));
        Assert.Equal([stream.EventsFilter], consumer.FilterSubjects);
        Assert.True(consumer.Wants(stream.EventSubject(message)));
        Assert.False(consumer.Wants($"{stream.Prefix}.outro.assunto"));
        Assert.Equal(ReadState.Read, consumer.StateOf(receipt.Sequence));
        Assert.Equal(ReadState.Waiting, consumer.StateOf(receipt.Sequence + 1));
        Assert.Empty(await inspector.ConsumersAsync($"NAO_EXISTE_{Guid.NewGuid():N}", Token));

        // Uma recusa vai para a fila de falhas do consumidor: o produtor vê a contagem, por app e tipo.
        var rejected = Samples.Contact();
        rejectedIds.Add(rejected.Id);
        await app.Publisher.PublishAsync(rejected, stream.EventSubject(rejected), Token);
        await stream.WaitForAsync($"{stream.DeadLetterPrefix}.worker.{rejected.Type}", Token);

        Assert.Equal([new DeadLetterCount("worker", rejected.Type, 1)], await inspector.DeadLettersAsync(["foundation.sample.>"], Token));
        Assert.Empty(await inspector.DeadLettersAsync(["foundation.integration.>"], Token));
    }

    [Theory]
    [InlineData("foundation.sample.>", "foundation.sample.contact.created.v1.0192", true)]
    [InlineData("foundation.sample.>", "foundation.crm", false)]
    [InlineData("foundation.sample.contact.created.v1.*", "foundation.sample.contact.created.v1.0192", true)]
    [InlineData("foundation.sample.contact.created.v1.*", "foundation.sample.contact.created.v1.0192.x", false)]
    [InlineData("foundation.sample.contact.created.v1.*", "foundation.sample.contact.updated.v1.0192", false)]
    [InlineData("a.b", "a.b", true)]
    [InlineData("a.b", "a.b.c", false)]
    public void Subject_filters_follow_the_nats_rules(string filter, string subject, bool matches) =>
        Assert.Equal(matches, SubjectFilter.Matches(filter, subject));

    [Fact]
    public void Catalog_streams_are_created_from_the_contract()
    {
        var definition = Assert.Single(ContractCatalog.Streams, candidate => candidate.Name == "SAMPLE");

        var config = StreamProvisioner.ToConfig(definition, replicas: 1);

        Assert.Equal(definition.Subjects, config.Subjects);
        Assert.Equal(TimeSpan.FromMinutes(definition.DuplicateWindowMinutes), config.DuplicateWindow);
        Assert.Equal(TimeSpan.FromDays(definition.MaxAgeDays), config.MaxAge);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (!await condition())
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                throw new TimeoutException("A condição não se cumpriu a tempo.");
            }

            await Task.Delay(50, Token);
        }
    }
}
