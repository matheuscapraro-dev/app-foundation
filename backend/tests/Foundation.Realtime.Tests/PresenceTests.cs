using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Foundation.Realtime.AspNetCore;

namespace Foundation.Realtime.Tests;

/// <summary>Quem está com o registro aberto: as rotas, o aviso entre instâncias e o sumiço de quem para de dar sinal.</summary>
public sealed class PresenceTests(RealtimeApp app) : IClassFixture<RealtimeApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly PresenceRecord Order = PresenceRecord.TryCreate("Order", "1")!;

    [Fact]
    public async Task Each_person_sees_who_else_has_the_record_open_until_they_leave()
    {
        var (tenant, ana, bia) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var path = $"/presence/Order/{Guid.NewGuid()}";

        Assert.Empty((await StayAsync(tenant, ana, path)).People);
        var seen = await StayAsync(tenant, bia, path);
        Assert.Equal(ana, Assert.Single(seen.People).UserId);
        Assert.Equal(20, seen.RefreshSeconds);
        Assert.Equal(bia, Assert.Single((await StayAsync(tenant, ana, path)).People).UserId);

        // Outro registro e outra empresa não se misturam.
        Assert.Empty((await StayAsync(tenant, Guid.NewGuid(), $"/presence/Order/{Guid.NewGuid()}")).People);
        Assert.Empty((await StayAsync(Guid.NewGuid(), Guid.NewGuid(), path)).People);

        using var left = await SendAsync(HttpMethod.Delete, tenant, bia, path);
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        Assert.Empty((await StayAsync(tenant, ana, path)).People);
    }

    [Fact]
    public async Task Without_a_session_or_with_a_strange_record_it_refuses()
    {
        using var anonymous = await app.Client.PutAsync("/presence/Order/1", null, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        using var strange = await SendAsync(HttpMethod.Put, Guid.NewGuid(), Guid.NewGuid(), "/presence/Order/a%7Cb");
        Assert.Equal(HttpStatusCode.BadRequest, strange.StatusCode);
    }

    [Fact]
    public async Task What_another_instance_announces_in_the_database_shows_up_here()
    {
        var (tenant, away, here) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var signal = new PresenceSignal(tenant, away, Order, Present: true).Format();
        var board = app.Services.GetRequiredService<PresenceBoard>();

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RealtimeTestContext>();
        for (var i = 0; i < 100 && board.Others(tenant, here, Order).Count == 0; i++)
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_notify('foundation_realtime', {signal})", Ct);
            await Task.Delay(50, Ct);
        }

        Assert.Equal(away, Assert.Single(board.Others(tenant, here, Order)).UserId);
    }

    [Fact]
    public void Whoever_stops_signalling_disappears_and_does_not_stay_in_memory()
    {
        var time = new FakeTimeProvider();
        var board = new PresenceBoard(time);
        var (tenant, ana, bia) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var arrived = time.GetUtcNow();
        board.Apply(new PresenceSignal(tenant, ana, Order, Present: true));

        time.Advance(TimeSpan.FromSeconds(50));
        board.Apply(new PresenceSignal(tenant, ana, Order, Present: true));
        time.Advance(TimeSpan.FromSeconds(50));
        Assert.Equal(new PersonPresence(ana, arrived), Assert.Single(board.Others(tenant, bia, Order)));

        time.Advance(TimeSpan.FromSeconds(10));
        Assert.Empty(board.Others(tenant, bia, Order));

        board.Apply(new PresenceSignal(tenant, bia, PresenceRecord.TryCreate("Order", "2")!, Present: true));
        Assert.Equal(1, board.RecordCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0199a0000000700080000000000000f1")]
    [InlineData("presence|x|y|1|Order|1")]
    [InlineData("presence|0199a0000000700080000000000000f1|0199a0000000700080000000000000f1|2|Order|1")]
    public void Any_other_notice_in_the_channel_is_not_a_presence(string payload) => Assert.Null(PresenceSignal.TryParse(payload));

    private async Task<PresenceResponse> StayAsync(Guid tenant, Guid user, string path)
    {
        using var response = await SendAsync(HttpMethod.Put, tenant, user, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PresenceResponse>(Ct))!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, Guid tenant, Guid user, string path)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-User", user.ToString());
        request.Headers.Add("X-Tenant", tenant.ToString());
        return await app.Client.SendAsync(request, Ct);
    }
}
