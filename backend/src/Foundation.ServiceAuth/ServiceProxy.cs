using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Foundation.Web;

namespace Foundation.ServiceAuth;

/// <summary>
/// O repasse que deixa a tela de um app usar as rotas de serviço de outro pelo próprio servidor: o
/// navegador fala só com o app em que está (o mesmo login, sem CORS), e o servidor chama o outro app em
/// nome da pessoa (<see cref="ServiceActorHandler"/>). É como os componentes de um app aparecem dentro
/// de outro.
/// </summary>
public static class ServiceProxy
{
    private static readonly HashSet<string> Forwarded = new(StringComparer.OrdinalIgnoreCase) { "Accept", "Accept-Language", "If-None-Match" };

    /// <summary>
    /// <c>{prefix}/x</c> deste app vira <c>{upstream}/x</c> do app <paramref name="service"/>. Só para quem
    /// está logado aqui; o outro app aplica as regras dele. Ex.:
    /// <c>api.MapFoundationServiceProxy("/tasks", "tasks")</c> leva <c>/api/v1/tasks/…</c> a <c>/api/svc/v1/…</c> do tasks.
    /// </summary>
    public static RouteHandlerBuilder MapFoundationServiceProxy(
        this IEndpointRouteBuilder routes,
        string prefix,
        string service,
        string upstream = "api/svc/v1")
    {
        ArgumentNullException.ThrowIfNull(routes);
        var name = ServiceClientDependencyInjection.ClientName(service);
        return routes.Map($"{prefix.TrimEnd('/')}/{{**path}}", async (HttpContext context, string? path, IHttpClientFactory clients) =>
            {
                using var request = new HttpRequestMessage(
                    new HttpMethod(context.Request.Method),
                    $"{upstream.Trim('/')}/{path}{context.Request.QueryString}");
                foreach (var header in context.Request.Headers.Where(header => Forwarded.Contains(header.Key)))
                {
                    request.Headers.TryAddWithoutValidation(header.Key, [.. header.Value]);
                }

                if (context.Request.ContentLength > 0 || context.Request.Headers.TransferEncoding.Count > 0)
                {
                    request.Content = new StreamContent(context.Request.Body);
                    if (context.Request.ContentType is { } contentType)
                    {
                        request.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
                    }
                }

                HttpResponseMessage response;
                try
                {
                    response = await clients.CreateClient(name).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
                }
                catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !context.RequestAborted.IsCancellationRequested)
                {
                    await context.WriteProblemAsync(StatusCodes.Status503ServiceUnavailable, ServiceProxyErrors.Unavailable, "O outro app não respondeu agora. Tente de novo em instantes.");
                    return;
                }

                using (response)
                {
                    context.Response.StatusCode = (int)response.StatusCode;
                    if (response.Content.Headers.ContentType is { } type)
                    {
                        context.Response.ContentType = type.ToString();
                    }

                    if (response.Headers.ETag is { } etag)
                    {
                        context.Response.Headers.ETag = etag.ToString();
                    }

                    await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
                }
            })
            .RequireAuthorization()
            .ExcludeFromDescription();
    }
}

public static class ServiceProxyErrors
{
    public const string Unavailable = "service.unavailable";
}
