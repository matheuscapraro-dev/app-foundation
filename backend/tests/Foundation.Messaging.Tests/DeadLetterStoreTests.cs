using Microsoft.Extensions.DependencyInjection;
using Foundation.Contracts;

namespace Foundation.Messaging.Tests;

/// <summary>Ler, reler e apagar a fila de falhas do app, sem enxergar a de outro app.</summary>
public sealed class DeadLetterStoreTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lists_the_newest_first_with_reason_and_body_and_can_read_and_delete_one()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var script = new HandlerScript { Respond = _ => HandleResult.Reject("sem mapeamento: conexão ausente") };
        await using var app = await MessagingHost.StartAsync(stream, script, cancellationToken: Token);
        var first = Samples.Contact();
        var second = Samples.Contact();
        await app.Publisher.PublishAsync(first, stream.EventSubject(first), Token);
        await app.Publisher.PublishAsync(second, stream.EventSubject(second), Token);
        var store = app.Services.GetRequiredService<DeadLetterStore>();
        await WaitUntilAsync(async () => await store.CountAsync(Token) == 2);

        var page = await store.ListAsync(DateTimeOffset.UtcNow.AddHours(-1), limit: 10, Token);

        Assert.Equal(2, page.Total);
        Assert.False(page.Truncated);
        Assert.Equal([second.Id, first.Id], page.Items.Select(item => CloudEvent.Parse(item.Body.Span).Id));
        var newest = page.Items[0];
        Assert.Equal(MessageTypes.SampleContactCreatedV1, newest.Type);
        Assert.Equal("sem mapeamento: conexão ausente", newest.Reason);
        Assert.Equal("tests", newest.Consumer);
        Assert.Equal(1, newest.Deliveries);
        Assert.Equal(stream.EventSubject(second), newest.OriginalSubject);

        var read = await store.GetAsync(newest.Sequence, Token);
        // O horário vem com precisão diferente pelas duas APIs do NATS (consumidor e leitura direta).
        Assert.Equal(newest with { Body = default, StoredAt = default }, read! with { Body = default, StoredAt = default });
        Assert.Equal(newest.StoredAt, read.StoredAt, TimeSpan.FromMilliseconds(1));
        Assert.Equal(newest.Body.ToArray(), read.Body.ToArray());

        Assert.True(await store.DeleteAsync(newest.Sequence, Token));
        Assert.False(await store.DeleteAsync(newest.Sequence, Token));
        Assert.Null(await store.GetAsync(newest.Sequence, Token));
        Assert.Equal(1, await store.CountAsync(Token));
    }

    [Fact]
    public async Task Keeps_only_the_newest_when_there_are_more_than_the_limit()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        var script = new HandlerScript { Respond = _ => HandleResult.Reject("x") };
        await using var app = await MessagingHost.StartAsync(stream, script, cancellationToken: Token);
        var messages = Enumerable.Range(0, 3).Select(_ => Samples.Contact()).ToList();
        foreach (var message in messages)
        {
            await app.Publisher.PublishAsync(message, stream.EventSubject(message), Token);
        }

        var store = app.Services.GetRequiredService<DeadLetterStore>();
        await WaitUntilAsync(async () => await store.CountAsync(Token) == 3);

        var page = await store.ListAsync(DateTimeOffset.UtcNow.AddHours(-1), limit: 2, Token);

        Assert.True(page.Truncated);
        Assert.Equal([messages[2].Id, messages[1].Id], page.Items.Select(item => CloudEvent.Parse(item.Body.Span).Id));
    }

    [Fact]
    public async Task An_empty_queue_and_another_apps_messages_are_invisible()
    {
        await using var stream = await IsolatedStream.CreateAsync(Token);
        await using var app = await MessagingHost.StartAsync(stream, cancellationToken: Token);
        var store = app.Services.GetRequiredService<DeadLetterStore>();
        var foreign = await stream.JetStream.PublishAsync($"{stream.DeadLetterPrefix}.sample.x", new byte[] { 1 }, cancellationToken: Token);

        var page = await store.ListAsync(DateTimeOffset.UtcNow.AddHours(-1), limit: 10, Token);

        Assert.Empty(page.Items);
        Assert.Null(await store.GetAsync(foreign.Seq, Token));
        Assert.False(await store.DeleteAsync(foreign.Seq, Token));
    }

    [Fact]
    public void Headers_read_from_the_stream_api_are_decoded()
    {
        var raw = Convert.ToBase64String("NATS/1.0\r\nfoundation-dlq-reason: sem: mapeamento\r\nNats-Msg-Id: 1\r\n\r\n"u8.ToArray());

        var headers = DeadLetterStore.ParseHeaders(raw)!;

        Assert.Equal("sem: mapeamento", headers[MessageHeaders.DeadLetterReason].ToString());
        Assert.Null(DeadLetterStore.ParseHeaders(null));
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
