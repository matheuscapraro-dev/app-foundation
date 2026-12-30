using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Foundation.Persistence;

namespace Foundation.Web;

/// <summary>Como uma exceção conhecida vira resposta: status, código e mensagem para quem chamou.</summary>
public sealed record ExceptionProblem(int StatusCode, string Code, string Detail);

/// <summary>
/// Ponto de extensão do tratamento de exceções: o app registra os seus
/// (<c>services.AddSingleton&lt;IExceptionProblemMapper, ...&gt;()</c>) para exceções que conhece. O
/// primeiro que responder vence; os do app rodam antes dos da plataforma.
/// </summary>
public interface IExceptionProblemMapper
{
    ExceptionProblem? Map(Exception exception);
}

/// <summary>Requisição ilegível e as violações do banco que a pessoa consegue resolver (duplicado, edição concorrente).</summary>
internal sealed class PlatformExceptionMapper : IExceptionProblemMapper
{
    public ExceptionProblem? Map(Exception exception) => exception switch
    {
        BadHttpRequestException badRequest => FromStatus(badRequest.StatusCode),
        _ when DatabaseErrors.IsUniqueViolation(exception) => new(
            StatusCodes.Status409Conflict,
            HttpErrorCodes.Duplicate,
            "Já existe um registro com esses dados."),
        _ when DatabaseErrors.IsConcurrencyConflict(exception) => new(
            StatusCodes.Status409Conflict,
            HttpErrorCodes.ConcurrentUpdate,
            "Este registro foi alterado por outra pessoa. Recarregue e tente de novo."),
        _ => null,
    };

    private static ExceptionProblem FromStatus(int statusCode)
    {
        var (code, detail) = HttpErrorCodes.ForStatus(statusCode);
        return new(statusCode, code, detail);
    }
}

/// <summary>
/// Último recurso para exceções não tratadas. A resposta nunca expõe detalhes internos; o que
/// permite investigar é o <c>traceId</c> devolvido, que liga a resposta ao log e ao trace.
/// </summary>
internal sealed partial class GlobalExceptionHandler(
    IEnumerable<IExceptionProblemMapper> mappers,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    private readonly IExceptionProblemMapper[] _mappers =
        [.. mappers.Where(mapper => mapper is not PlatformExceptionMapper), new PlatformExceptionMapper()];

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var problem = _mappers.Select(mapper => mapper.Map(exception)).FirstOrDefault(found => found is not null);

        if (problem is null || problem.StatusCode >= StatusCodes.Status500InternalServerError)
        {
            LogUnhandled(exception, httpContext.Request.Method, httpContext.Request.Path);
            var (code, detail) = HttpErrorCodes.ForStatus(StatusCodes.Status500InternalServerError);
            problem ??= new(StatusCodes.Status500InternalServerError, code, detail);
        }
        else
        {
            LogRejected(exception, httpContext.Request.Method, httpContext.Request.Path, problem.StatusCode, problem.Code);
        }

        await httpContext.WriteProblemAsync(problem.StatusCode, problem.Code, problem.Detail);
        return true;
    }

    [LoggerMessage(EventId = 3000, Level = LogLevel.Error, Message = "Erro não tratado em {Method} {Path}")]
    private partial void LogUnhandled(Exception exception, string method, string path);

    [LoggerMessage(
        EventId = 3001,
        Level = LogLevel.Warning,
        Message = "Requisição {Method} {Path} recusada com {StatusCode} ({Code})")]
    private partial void LogRejected(Exception exception, string method, string path, int statusCode, string code);
}
