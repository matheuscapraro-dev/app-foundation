using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Foundation.Web;

/// <summary>
/// Cabeçalhos de segurança para uma API que só devolve JSON: nada dela deve ser renderizado,
/// embutido em iframe nem guardado em cache compartilhado.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    /// <summary>A documentação interativa (só em desenvolvimento), que precisa carregar scripts e estilos.</summary>
    public const string ApiReferencePath = "/scalar";

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.OnStarting(static state =>
        {
            var httpContext = (HttpContext)state;
            var headers = httpContext.Response.Headers;

            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";

            if (!httpContext.Request.Path.StartsWithSegments(ApiReferencePath, StringComparison.OrdinalIgnoreCase))
            {
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
            }

            if (string.IsNullOrEmpty(headers.CacheControl))
            {
                headers.CacheControl = "no-store";
            }

            return Task.CompletedTask;
        }, context);

        return next(context);
    }
}

/// <summary>
/// Defesa contra CSRF para autenticação por cookie. O cookie já é SameSite=Lax; aqui recusamos
/// qualquer requisição que altera dados vinda de outro site, olhando Sec-Fetch-Site e Origin
/// (cabeçalhos que o navegador preenche e uma página maliciosa não consegue forjar).
/// </summary>
public sealed class CsrfProtectionMiddleware(RequestDelegate next, IOptions<SecurityOptions> options)
{
    private readonly HashSet<string> _allowedOrigins = new(
        options.Value.AllowedOrigins.Select(origin => origin.TrimEnd('/')),
        StringComparer.OrdinalIgnoreCase);

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (IsSafeMethod(context.Request.Method) || IsTrustedSource(context.Request))
        {
            await next(context);
            return;
        }

        await context.WriteProblemAsync(
            StatusCodes.Status403Forbidden,
            HttpErrorCodes.CrossSiteRequest,
            "Requisição recusada: veio de uma origem não autorizada.");
    }

    private static bool IsSafeMethod(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

    private bool IsTrustedSource(HttpRequest request)
    {
        if (string.Equals(request.Headers["Sec-Fetch-Site"], "cross-site", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var origin = request.Headers.Origin.ToString();
        if (origin.Length == 0)
        {
            // Sem Origin não é um navegador (ou é navegação do mesmo site): não há cookie de vítima em jogo.
            return true;
        }

        return _allowedOrigins.Contains(origin)
            || string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase);
    }
}
