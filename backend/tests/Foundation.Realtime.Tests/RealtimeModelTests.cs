using Microsoft.Extensions.Time.Testing;

namespace Foundation.Realtime.Tests;

/// <summary>As regras puras: quem recebe um evento, de onde dá para retomar e o aviso entre conexões.</summary>
public sealed class RealtimeModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(5, 3, 7, true)]
    [InlineData(7, 3, 7, true)]
    [InlineData(2, 3, 7, true)]
    [InlineData(1, 3, 7, false)]
    [InlineData(8, 3, 7, false)]
    [InlineData(-1, 3, 7, false)]
    public void A_position_can_be_resumed_only_while_the_next_events_are_still_kept(long seq, long oldest, long last, bool expected) =>
        Assert.Equal(expected, new RealtimeWindow(oldest, last).CanResumeFrom(seq));

    [Fact]
    public void An_empty_stream_resumes_only_from_its_last_position() =>
        Assert.Equal((true, false), (new RealtimeWindow(null, 4).CanResumeFrom(4), new RealtimeWindow(null, 4).CanResumeFrom(3)));

    [Fact]
    public void An_event_reaches_only_its_recipient_and_only_who_has_its_permission()
    {
        var (person, other) = (Guid.NewGuid(), Guid.NewGuid());
        var has = (string permission) => permission == "a";

        Assert.True(new RealtimeEvent(1, "x", "{}", null).IsFor(person, has));
        Assert.True(new RealtimeEvent(1, "x", "{}", "a").IsFor(person, has));
        Assert.False(new RealtimeEvent(1, "x", "{}", "b").IsFor(person, has));
        Assert.True(new RealtimeEvent(1, "x", "{}", null, person).IsFor(person, has));
        Assert.False(new RealtimeEvent(1, "x", "{}", null, other).IsFor(person, has));
    }

    [Fact]
    public async Task A_signal_before_waiting_is_kept_and_only_its_company_is_woken()
    {
        var clock = new FakeTimeProvider();
        var hub = new RealtimeHub(clock);
        var (tenant, other) = (Guid.NewGuid(), Guid.NewGuid());
        using var subscription = hub.Subscribe(tenant);
        using var bystander = hub.Subscribe(other);

        hub.Signal(tenant);
        hub.Signal(tenant);

        Assert.True(await subscription.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        var waiting = bystander.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        clock.Advance(TimeSpan.FromSeconds(6));
        Assert.False(await waiting);
        Assert.Equal(2, hub.SubscriptionCount);
    }
}
