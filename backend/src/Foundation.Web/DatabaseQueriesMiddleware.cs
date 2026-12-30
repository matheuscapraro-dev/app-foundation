using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Persistence.Diagnostics;

namespace Foundation.Web;

/// <summary>
/// Conta as consultas ao banco de cada requisição (<see cref="DatabaseQueries"/>), da autenticação à
/// resposta: vira métrica por rota, tag no trace, aviso no log acima de
/// <see cref="DatabaseQueriesOptions.WarnAbove"/> e, se ligado, o cabeçalho <c>Server-Timing</c>.
/// </summary>
public sealed partial class DatabaseQueriesMiddleware(
    RequestDelegate next,
    IOptions<DatabaseQueriesOptions> options,
    ILogger<DatabaseQueriesMiddleware> logger)
{
    /// <summary>Tag do trace da requisição com o número de consultas.</summary>
    public const string QueryCountTag = "db.query_count";

    private static readonly Meter Meter = new("Foundation.Web");

    private static readonly Histogram<int> QueriesPerRequest = Meter.CreateHistogram<int>(
        "foundation.http.server.db_queries",
        unit: "{query}",
        description: "Consultas ao banco por requisição HTTP, por rota.",
        advice: new InstrumentAdvice<int> { HistogramBucketBoundaries = [0, 1, 2, 3, 5, 8, 13, 21, 34, 55, 89] });

    private readonly DatabaseQueriesOptions _options = options.Value;

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var unit = DatabaseQueries.Begin();
        var queries = unit.Queries;

        if (_options.ServerTiming)
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers.Append("Server-Timing", string.Create(CultureInfo.InvariantCulture,
                    $"db;desc=\"{queries.Count}\";dur={queries.Elapsed.TotalMilliseconds:0.#}"));
                return Task.CompletedTask;
            });
        }

        try
        {
            await next(context);
        }
        finally
        {
            var count = queries.Count;
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
            if (route is not null)
            {
                QueriesPerRequest.Record(count, new KeyValuePair<string, object?>("http.route", route));
            }

            Activity.Current?.SetTag(QueryCountTag, count);
            if (count > _options.WarnAbove)
            {
                LogTooManyQueries(logger, context.Request.Method, route ?? context.Request.Path.Value, count,
                    queries.Elapsed.TotalMilliseconds);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "{Method} {Route} fez {QueryCount} consultas ao banco ({QueryMilliseconds:0} ms): provável N+1")]
    private static partial void LogTooManyQueries(ILogger logger, string method, string? route, int queryCount, double queryMilliseconds);
}
