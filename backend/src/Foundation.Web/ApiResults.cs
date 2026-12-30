using Microsoft.AspNetCore.Http;
using Foundation.Domain;

namespace Foundation.Web;

/// <summary>
/// Converte <see cref="Result"/> em resposta HTTP. Toda falha sai como ProblemDetails (RFC 9457)
/// com <c>code</c> (para o front decidir) e <c>traceId</c> (para achar a requisição nos traces).
/// </summary>
public static class ApiResults
{
    public static IResult ToOk<T>(this Result<T> result) =>
        result.Match(value => TypedResults.Ok(value), Problem);

    /// <summary>201 com o endereço do recurso criado, montado a partir do valor.</summary>
    public static IResult ToCreated<T>(this Result<T> result, Func<T, string> location) =>
        result.Match(value => TypedResults.Created(location(value), value), Problem);

    public static IResult ToNoContent(this Result result) =>
        result.IsSuccess ? TypedResults.NoContent() : Problem(result.Error);

    public static IResult Problem(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var extensions = new Dictionary<string, object?> { [ProblemFields.Code] = error.Code };

        if (error is { Type: ErrorType.Validation, Details: { } details })
        {
            return TypedResults.ValidationProblem(
                details.ToDictionary(pair => pair.Key, pair => pair.Value),
                detail: error.Message,
                extensions: extensions);
        }

        return TypedResults.Problem(detail: error.Message, statusCode: StatusCodeFor(error.Type), extensions: extensions);
    }

    public static int StatusCodeFor(ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status500InternalServerError,
    };
}
