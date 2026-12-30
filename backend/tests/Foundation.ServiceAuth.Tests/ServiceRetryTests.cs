using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.ServiceAuth.Tests;

/// <summary>
/// A chamada entre apps tenta de novo só a falha de passagem em que repetir é seguro, e o que sai para
/// quem chama, esgotadas as tentativas, é o mesmo que sairia sem elas.
/// </summary>
public sealed class ServiceRetryTests
{
    [Fact]
    public async Task A_read_that_hits_the_other_app_restarting_is_tried_again()
    {
        var other = new ScriptedApp(Status(HttpStatusCode.BadGateway), Status(HttpStatusCode.ServiceUnavailable), Status(HttpStatusCode.OK));

        using var response = await Client(other).GetAsync("api/svc/v1/catalog", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, other.Calls);
    }

    [Fact]
    public async Task A_write_whose_connection_was_refused_is_tried_again()
    {
        var other = new ScriptedApp(Refused(), Status(HttpStatusCode.Created));

        using var response = await Client(other).PostAsync("api/svc/v1/quote-requests", new StringContent("{}"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2, other.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_write_that_reached_the_other_app_is_not_repeated(HttpStatusCode status)
    {
        var other = new ScriptedApp(Status(status), Status(HttpStatusCode.Created));

        using var response = await Client(other).PostAsync("api/svc/v1/quote-requests", new StringContent("{}"), TestContext.Current.CancellationToken);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(1, other.Calls);
    }

    [Fact]
    public async Task A_write_cut_in_the_middle_is_not_repeated()
    {
        var other = new ScriptedApp(_ => throw new HttpRequestException(HttpRequestError.ResponseEnded, "reset", new IOException("reset")), Status(HttpStatusCode.Created));

        await Assert.ThrowsAsync<HttpRequestException>(() => Client(other).PostAsync("api/svc/v1/tasks", new StringContent("{}"), TestContext.Current.CancellationToken));
        Assert.Equal(1, other.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task An_answer_from_the_other_app_that_is_not_passing_is_not_repeated(HttpStatusCode status)
    {
        var other = new ScriptedApp(Status(status), Status(HttpStatusCode.OK));

        using var response = await Client(other).GetAsync("api/svc/v1/catalog", TestContext.Current.CancellationToken);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(1, other.Calls);
    }

    [Fact]
    public async Task When_the_other_app_stays_down_the_caller_gets_the_same_failure_as_before()
    {
        var other = new ScriptedApp(Refused(), Refused(), Refused(), Refused(), Refused());

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => Client(other).GetAsync("api/svc/v1/catalog", TestContext.Current.CancellationToken));

        Assert.Equal(HttpRequestError.ConnectionError, failure.HttpRequestError);
        Assert.Equal(4, other.Calls);
    }

    [Fact]
    public async Task The_retries_fit_in_the_time_limit_of_the_client_and_it_still_ends_as_a_timeout()
    {
        var other = new ScriptedApp(Enumerable.Repeat(Status(HttpStatusCode.ServiceUnavailable), 10).ToArray());

        await Assert.ThrowsAsync<TaskCanceledException>(() => Client(other, TimeSpan.FromMilliseconds(400)).GetAsync("api/svc/v1/catalog", TestContext.Current.CancellationToken));
        Assert.InRange(other.Calls, 1, 3);
    }

    private static HttpClient Client(ScriptedApp other, TimeSpan? timeout = null)
    {
        var services = new ServiceCollection();
        services.AddHttpClient("other", client =>
            {
                client.BaseAddress = new Uri("http://acc-other-api:8080/");
                client.Timeout = timeout ?? TimeSpan.FromSeconds(10);
            })
            .AddFoundationServiceRetry()
            .ConfigurePrimaryHttpMessageHandler(() => other);
        return services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>().CreateClient("other");
    }

    private static Func<HttpRequestMessage, HttpResponseMessage> Status(HttpStatusCode status) =>
        request => new HttpResponseMessage(status) { RequestMessage = request };

    private static Func<HttpRequestMessage, HttpResponseMessage> Refused() =>
        _ => throw new HttpRequestException(
            HttpRequestError.ConnectionError,
            "Connection refused (acc-other-api:8080)",
            new SocketException((int)SocketError.ConnectionRefused));

    /// <summary>O outro app, respondendo cada chamada com o próximo passo do roteiro.</summary>
    private sealed class ScriptedApp(params Func<HttpRequestMessage, HttpResponseMessage>[] script) : HttpMessageHandler
    {
        private int _calls;

        public int Calls => _calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var step = Interlocked.Increment(ref _calls) - 1;
            return Task.FromResult(script[Math.Min(step, script.Length - 1)](request));
        }
    }
}
