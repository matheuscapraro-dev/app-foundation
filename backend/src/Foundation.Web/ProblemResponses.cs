using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Web;

/// <summary>Os campos extras que todo ProblemDetails da Foundation leva.</summary>
public static class ProblemFields
{
    /// <summary>Código estável do erro, para o front decidir o que fazer.</summary>
    public const string Code = "code";

    /// <summary>Id do trace (32 hex), o que se cola na busca de traces.</summary>
    public const string TraceId = "traceId";
}

public static class ProblemResponses
{
    /// <summary>
    /// Escreve um ProblemDetails fora de um endpoint (middleware, handler de autenticação), pelo mesmo
    /// caminho dos endpoints: sai com <c>traceId</c> e respeita a negociação de conteúdo.
    /// </summary>
    public static async Task WriteProblemAsync(this HttpContext context, int statusCode, string code, string detail)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.StatusCode = statusCode;
        await context.RequestServices.GetRequiredService<IProblemDetailsService>().TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = statusCode,
                Detail = detail,
                Extensions = { [ProblemFields.Code] = code },
            },
        });
    }
}
