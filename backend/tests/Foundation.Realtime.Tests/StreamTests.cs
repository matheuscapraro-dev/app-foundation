using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Foundation.Identity;
using Foundation.Realtime.AspNetCore;

namespace Foundation.Realtime.Tests;

/// <summary>O stream de ponta a ponta: publicar no banco, transmitir por SSE, retomar e filtrar.</summary>
public sealed class StreamTests(RealtimeApp app) : IClassFixture<RealtimeApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Hint(Guid Id);

    [Fact]
    public async Task Without_a_session_the_stream_answers_401()
    {
        var response = await app.Client.GetAsync("/stream", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task It_says_hello_and_delivers_what_happens_afterwards_in_order()
    {
        var tenant = await app.NewCompanyAsync();
        await using var stream = await StreamClient.OpenAsync(app.Client, RealtimeApp.StreamRequest(Guid.NewGuid(), tenant));
        Assert.Equal(new StreamHello(0, false), await stream.HelloAsync());

        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        await app.PublishAsync(tenant, publisher => publisher.PublishAsync("thing.changed", new Hint(first), null, Ct));
        await app.PublishAsync(tenant, publisher => publisher.PublishAsync("thing.changed", new Hint(second), null, Ct));

        var one = await stream.NextAsync();
        var two = await stream.NextAsync();
        Assert.Equal(("thing.changed", "1", first), (one.EventType, one.EventId, IdOf(one)));
        Assert.Equal(("2", second), (two.EventId, IdOf(two)));
    }

    [Fact]
    public async Task It_resumes_from_a_position_and_asks_for_a_reload_when_the_position_makes_no_sense()
    {
        var tenant = await app.NewCompanyAsync();
        for (var i = 0; i < 3; i++)
        {
            await app.PublishAsync(tenant, publisher => publisher.PublishAsync("thing.changed", new Hint(Guid.NewGuid()), null, Ct));
        }

        await using (var resumed = await StreamClient.OpenAsync(app.Client, RealtimeApp.StreamRequest(Guid.NewGuid(), tenant, "?since=1")))
        {
            Assert.Equal(new StreamHello(1, false), await resumed.HelloAsync());
            Assert.Equal("2", (await resumed.NextAsync()).EventId);
            Assert.Equal("3", (await resumed.NextAsync()).EventId);
        }

        // O navegador reconectando manda Last-Event-ID, que vence o ?since.
        await using (var reconnected = await StreamClient.OpenAsync(app.Client, RealtimeApp.StreamRequest(Guid.NewGuid(), tenant, "?since=0"), lastEventId: "2"))
        {
            Assert.Equal(new StreamHello(2, false), await reconnected.HelloAsync());
            Assert.Equal("3", (await reconnected.NextAsync()).EventId);
        }

        await using var future = await StreamClient.OpenAsync(app.Client, RealtimeApp.StreamRequest(Guid.NewGuid(), tenant, "?since=99"));
        Assert.Equal(new StreamHello(3, true), await future.HelloAsync());
    }

    [Fact]
    public async Task One_company_never_sees_another_and_private_or_protected_events_reach_only_who_may_see_them()
    {
        var (tenant, other) = (await app.NewCompanyAsync(), await app.NewCompanyAsync());
        var (plain, manager, recipient) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await using var plainStream = await StreamClient.OpenAsync(app.Client, RealtimeApp.StreamRequest(plain, tenant));
        await using var managerStream = await StreamClient.OpenAsync(app.Client, RealtimeApp.StreamRequest(manager, tenant, "", RealtimeApp.ManagePermission));
        await using var recipientStream = await StreamClient.OpenAsync(app.Client, RealtimeApp.StreamRequest(recipient, tenant));
        await plainStream.HelloAsync();
        await managerStream.HelloAsync();
        await recipientStream.HelloAsync();

        await app.PublishAsync(other, publisher => publisher.PublishAsync("other.changed", new Hint(Guid.NewGuid()), null, Ct));
        await app.PublishAsync(tenant, publisher => publisher.PublishAsync("secret.changed", new Hint(Guid.NewGuid()), RealtimeApp.ManagePermission, Ct));
        await app.PublishAsync(tenant, publisher => publisher.PublishToUserAsync(recipient, "mine.changed", new Hint(Guid.NewGuid()), Ct));
        await app.PublishAsync(tenant, publisher => publisher.PublishAsync("public.changed", new Hint(Guid.NewGuid()), null, Ct));

        Assert.Equal(("public.changed", "3"), Of(await plainStream.NextAsync()));
        Assert.Equal(("secret.changed", "1"), Of(await managerStream.NextAsync()));
        Assert.Equal(("public.changed", "3"), Of(await managerStream.NextAsync()));
        Assert.Equal(("mine.changed", "2"), Of(await recipientStream.NextAsync()));
        Assert.Equal(("public.changed", "3"), Of(await recipientStream.NextAsync()));
    }

    [Fact]
    public async Task A_hint_from_outside_a_request_reaches_the_company_and_a_rolled_back_one_never_exists()
    {
        var tenant = await app.NewCompanyAsync();
        await using var stream = await StreamClient.OpenAsync(app.Client, RealtimeApp.StreamRequest(Guid.NewGuid(), tenant));
        await stream.HelloAsync();

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RealtimeTestContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);
            await scope.ServiceProvider.GetRequiredService<IRealtimePublisher>()
                .PublishInTenantAsync(tenant, "rolled.back", new Hint(Guid.NewGuid()), null, Ct);
            await transaction.RollbackAsync(Ct);
        }

        await using (var scope = app.Services.CreateAsyncScope())
        {
            // Sem empresa no escopo: um consumidor do barramento, por exemplo.
            await scope.ServiceProvider.GetRequiredService<IRealtimePublisher>()
                .PublishInTenantAsync(tenant, "outside.changed", new Hint(Guid.NewGuid()), null, Ct);
        }

        Assert.Equal(("outside.changed", "1"), Of(await stream.NextAsync()));
    }

    [Fact]
    public async Task An_idle_stream_sends_heartbeats_and_a_person_cannot_hold_more_connections_than_the_limit()
    {
        var tenant = await app.NewCompanyAsync();
        var person = Guid.NewGuid();
        await using var first = await StreamClient.OpenAsync(app.Client, RealtimeApp.StreamRequest(person, tenant));
        await using var second = await StreamClient.OpenAsync(app.Client, RealtimeApp.StreamRequest(person, tenant));
        await first.HelloAsync();
        await second.HelloAsync();

        var ping = await first.NextAsync(includePings: true);
        Assert.Equal((StreamEndpoints.PingEvent, "0"), Of(ping));

        var third = await StreamClient.SendAsync(app.Client, RealtimeApp.StreamRequest(person, tenant));
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.Contains(StreamEndpoints.TooManyStreams, await third.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_cursor_answers_the_last_position_and_pruning_keeps_it_while_old_events_go()
    {
        var tenant = await app.NewCompanyAsync();
        await app.PublishAsync(tenant, publisher => publisher.PublishAsync("thing.changed", new Hint(Guid.NewGuid()), null, Ct));
        await app.PublishAsync(tenant, publisher => publisher.PublishAsync("thing.changed", new Hint(Guid.NewGuid()), null, Ct));

        await using var scope = app.Services.CreateAsyncScope();
        var cursor = scope.ServiceProvider.GetRequiredService<IRealtimeCursor>();
        Assert.Equal(2, await cursor.GetLastSeqAsync(tenant, Ct));

        var store = scope.ServiceProvider.GetRequiredService<RealtimeStore<RealtimeTestContext>>();
        await store.PruneAsync(DateTimeOffset.UtcNow.AddMinutes(1), Ct);

        var feed = scope.ServiceProvider.GetRequiredService<IRealtimeFeed>();
        var window = await feed.GetWindowAsync(tenant, Ct);
        Assert.Equal(new RealtimeWindow(null, 2), window);
        Assert.False(window.CanResumeFrom(1));
        Assert.True(window.CanResumeFrom(2));
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<RealtimeTestContext>().Set<StreamEvent>().CountAsync(e => e.TenantId == tenant, Ct));
    }

    private static Guid IdOf(System.Net.ServerSentEvents.SseItem<string> item) =>
        System.Text.Json.JsonDocument.Parse(item.Data).RootElement.GetProperty("id").GetGuid();

    private static (string, string?) Of(System.Net.ServerSentEvents.SseItem<string> item) => (item.EventType, item.EventId);
}
