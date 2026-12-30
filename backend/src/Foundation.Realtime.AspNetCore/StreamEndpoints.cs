using System.Collections.Concurrent;
using System.Globalization;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Web;

namespace Foundation.Realtime.AspNetCore;

/// <summary>
/// O stream de eventos das telas (Server-Sent Events). Uma conexão por aba, com tudo o que acontece
/// na empresa e a pessoa pode ver. Contrato:
/// <list type="bullet">
/// <item><c>hello</c> abre a conversa: <c>{"seq": N, "reset": bool, "heartbeatMs": N}</c>. Com
/// <c>reset</c>, a posição pedida não pôde ser retomada e a tela deve recarregar os dados que mostra.
/// <c>heartbeatMs</c> é o intervalo máximo entre mensagens: se passar bem mais que isso em silêncio,
/// a tela deve considerar a conexão morta e abrir outra.</item>
/// <item>Cada evento leva <c>id</c> = <c>seq</c>, <c>event</c> = nome estável e <c>data</c> = JSON.</item>
/// <item><c>ping</c> é sinal de vida; o <c>id</c> dele avança a posição mesmo sem evento visível.</item>
/// </list>
/// Para retomar, o navegador manda <c>Last-Event-ID</c> sozinho ao reconectar; numa conexão nova a
/// tela informa <c>?since=</c> (o <c>streamSeq</c> de <c>/auth/me</c> ou o último <c>seq</c> visto).
/// </summary>
public static class StreamEndpoints
{
    public const string HelloEvent = "hello";
    public const string PingEvent = "ping";

    /// <summary>Código do erro de abas demais abertas com a mesma conta.</summary>
    public const string TooManyStreams = "stream.too_many_connections";

    private const int BatchSize = 200;

    /// <summary>
    /// <c>GET {pattern}</c> (padrão <c>/stream</c>, dentro do grupo da API). Exige a sessão de uma empresa;
    /// cada evento com permissão passa pelo <see cref="IPermissionEvaluator"/> do app.
    /// </summary>
    public static RouteHandlerBuilder MapFoundationStream(this IEndpointRouteBuilder routes, string pattern = "/stream")
    {
        ArgumentNullException.ThrowIfNull(routes);
        return routes.MapGet(pattern, Results<ServerSentEventsResult<string>, ProblemHttpResult> (
                long? since,
                HttpContext http,
                IUserContext currentUser,
                IRealtimeFeed feed,
                StreamConnections connections,
                IPermissionEvaluator permissions,
                IOptions<RealtimeOptions> options,
                TimeProvider timeProvider) =>
            {
                if (currentUser is not { TenantId: { } tenantId, UserId: { } userId })
                {
                    return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);
                }

                var lease = connections.TryAcquire(userId, options.Value.MaxConnectionsPerUser);
                if (lease is null)
                {
                    return TypedResults.Problem(
                        detail: "Há abas demais abertas com esta conta. Feche algumas e tente de novo.",
                        statusCode: StatusCodes.Status429TooManyRequests,
                        extensions: new Dictionary<string, object?> { [ProblemFields.Code] = TooManyStreams });
                }

                http.Response.RegisterForDispose(lease);

                // Diz ao nginx para não segurar a resposta: cada evento precisa sair na hora.
                http.Response.Headers["X-Accel-Buffering"] = "no";

                var position = ReadLastEventId(http.Request) ?? since;
                return TypedResults.ServerSentEvents(StreamAsync(
                    feed,
                    tenantId,
                    userId,
                    PermissionCache(permissions, http.User),
                    position,
                    options.Value,
                    timeProvider,
                    http.RequestAborted));
            })
            .WithName("Stream")
            .WithTags("Stream")
            .WithSummary("Stream de eventos da empresa (Server-Sent Events), com retomada por posição.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    /// <summary>O que o <see cref="MapFoundationStream"/> usa (o limite de conexões por pessoa). Chame na API, junto do <c>AddFoundationRealtime</c>.</summary>
    public static IServiceCollection AddFoundationStreamEndpoint(this IServiceCollection services)
    {
        services.TryAddSingleton<StreamConnections>();
        return services;
    }

    // A sessão não muda durante a conexão: cada permissão é perguntada ao app uma vez só.
    private static Func<string, bool> PermissionCache(IPermissionEvaluator evaluator, ClaimsPrincipal user)
    {
        var answers = new Dictionary<string, bool>(StringComparer.Ordinal);
        return permission =>
        {
            if (!answers.TryGetValue(permission, out var allowed))
            {
                allowed = evaluator.HasPermission(user, permission);
                answers[permission] = allowed;
            }

            return allowed;
        };
    }

    private static long? ReadLastEventId(HttpRequest request) =>
        long.TryParse(request.Headers["Last-Event-ID"], NumberStyles.None, CultureInfo.InvariantCulture, out var seq)
            ? seq
            : null;

    private static async IAsyncEnumerable<SseItem<string>> StreamAsync(
        IRealtimeFeed feed,
        Guid tenantId,
        Guid userId,
        Func<string, bool> hasPermission,
        long? requestedPosition,
        RealtimeOptions options,
        TimeProvider timeProvider,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Assina antes de ler: um evento publicado entre a leitura e a espera já deixa o aviso guardado.
        using var subscription = feed.Subscribe(tenantId);

        var window = await feed.GetWindowAsync(tenantId, cancellationToken);
        var reset = requestedPosition is { } requested && !window.CanResumeFrom(requested);
        var cursor = requestedPosition is { } position && !reset ? position : window.LastSeq;

        var heartbeatMs = (long)options.HeartbeatInterval.TotalMilliseconds;

        yield return new SseItem<string>(
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""{"seq":{{cursor}},"reset":{{(reset ? "true" : "false")}},"heartbeatMs":{{heartbeatMs}}}"""),
            HelloEvent)
        {
            EventId = Format(cursor),

            // Espalha as reconexões: se a API reiniciar, as telas não voltam todas no mesmo instante.
            ReconnectionInterval = TimeSpan.FromMilliseconds(1000 + Random.Shared.Next(2000)),
        };

        var deadline = timeProvider.GetUtcNow() + options.MaxConnectionLifetime;

        while (!cancellationToken.IsCancellationRequested && timeProvider.GetUtcNow() < deadline)
        {
            var events = await feed.ReadAfterAsync(tenantId, cursor, BatchSize, cancellationToken);

            foreach (var realtimeEvent in events)
            {
                cursor = realtimeEvent.Seq;

                if (realtimeEvent.IsFor(userId, hasPermission))
                {
                    yield return new SseItem<string>(realtimeEvent.Payload, realtimeEvent.Type)
                    {
                        EventId = Format(cursor),
                    };
                }
            }

            if (events.Count == BatchSize)
            {
                continue;
            }

            if (!await subscription.WaitAsync(options.HeartbeatInterval, cancellationToken))
            {
                // Sem aviso no intervalo: manda sinal de vida e, na volta do laço, confere o banco
                // mesmo assim (rede de segurança para um aviso perdido).
                yield return new SseItem<string>("{}", PingEvent) { EventId = Format(cursor) };
            }
        }
    }

    private static string Format(long seq) => seq.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// Conta as conexões de stream por pessoa nesta instância, para uma conta só não ocupar todas as
/// conexões do servidor (por engano ou de propósito).
/// </summary>
public sealed class StreamConnections
{
    private readonly ConcurrentDictionary<Guid, int> _byUser = new();

    public IDisposable? TryAcquire(Guid userId, int limit)
    {
        while (true)
        {
            var current = _byUser.GetOrAdd(userId, 0);
            if (current >= limit)
            {
                return null;
            }

            if (_byUser.TryUpdate(userId, current + 1, current))
            {
                RealtimeTelemetry.Connections.Add(1);
                return new Lease(this, userId);
            }
        }
    }

    private void Release(Guid userId)
    {
        while (true)
        {
            if (!_byUser.TryGetValue(userId, out var current))
            {
                return;
            }

            var done = current <= 1
                ? _byUser.TryRemove(new KeyValuePair<Guid, int>(userId, current))
                : _byUser.TryUpdate(userId, current - 1, current);

            if (done)
            {
                RealtimeTelemetry.Connections.Add(-1);
                return;
            }
        }
    }

    private sealed class Lease(StreamConnections owner, Guid userId) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.Release(userId);
            }
        }
    }
}
