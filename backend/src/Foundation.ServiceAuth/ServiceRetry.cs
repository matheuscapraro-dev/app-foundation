using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace Foundation.ServiceAuth;

/// <summary>
/// Tenta de novo uma chamada entre apps que falhou de passagem (o outro app reiniciando num deploy, por
/// exemplo), só quando repetir é seguro:
/// <list type="bullet">
/// <item>leitura (<c>GET</c>, <c>HEAD</c>): falha de rede ou resposta 502, 503 ou 504;</item>
/// <item>qualquer outro método: só quando o pedido nem chegou ao outro app (nome que não resolve ou conexão
/// recusada). Um 5xx num <c>POST</c> pode ter sido feito lá, então volta para quem chamou como antes.</item>
/// </list>
/// O tempo total segue o <see cref="ServiceEndpoint.Timeout"/> do cliente (as tentativas cabem dentro dele) e,
/// esgotadas as tentativas, quem chama recebe a mesma resposta ou exceção que receberia sem elas.
/// </summary>
internal static class ServiceRetry
{
    public const string PipelineName = "foundation-service-retry";

    public static IHttpClientBuilder AddFoundationServiceRetry(this IHttpClientBuilder builder)
    {
        builder.AddResilienceHandler(PipelineName, pipeline => pipeline.AddRetry(Options()));
        return builder;
    }

    internal static HttpRetryStrategyOptions Options() => new()
    {
        MaxRetryAttempts = 3,
        BackoffType = DelayBackoffType.Exponential,
        Delay = TimeSpan.FromMilliseconds(300),
        MaxDelay = TimeSpan.FromSeconds(2),
        UseJitter = true,
        // Um Retry-After longo estouraria o prazo da pessoa que está esperando; o prazo é o do cliente.
        ShouldRetryAfterHeader = false,
        ShouldHandle = args => ValueTask.FromResult(ShouldRetry(args.Context.GetRequestMessage(), args.Outcome)),
    };

    internal static bool ShouldRetry(HttpRequestMessage? request, Outcome<HttpResponseMessage> outcome)
    {
        if (request is null || outcome.Exception is OperationCanceledException)
        {
            return false;
        }

        if (outcome.Exception is { } exception)
        {
            return NeverReachedTheOtherApp(exception) || (IsRead(request) && exception is HttpRequestException);
        }

        return IsRead(request) && outcome.Result?.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
    }

    private static bool IsRead(HttpRequestMessage request) => request.Method == HttpMethod.Get || request.Method == HttpMethod.Head;

    /// <summary>O pedido não saiu daqui: o nome do outro app não resolveu ou a conexão foi recusada.</summary>
    private static bool NeverReachedTheOtherApp(Exception exception)
    {
        if (exception is not HttpRequestException http)
        {
            return false;
        }

        if (http.HttpRequestError == HttpRequestError.NameResolutionError)
        {
            return true;
        }

        for (var inner = exception.InnerException; inner is not null; inner = inner.InnerException)
        {
            if (inner is SocketException { SocketErrorCode: SocketError.ConnectionRefused or SocketError.HostNotFound or SocketError.TryAgain })
            {
                return true;
            }
        }

        return false;
    }
}
