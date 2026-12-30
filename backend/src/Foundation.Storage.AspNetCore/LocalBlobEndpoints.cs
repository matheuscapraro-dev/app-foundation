using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Foundation.Storage.Local;

namespace Foundation.Storage.AspNetCore;

public static class LocalBlobEndpoints
{
    /// <summary>
    /// Atende os links do disco local em <c>Storage:Local:BasePath</c> (relativo à raiz do app, por
    /// isso o app passa o caminho que sobra depois do grupo onde mapeia). Anônimo de propósito: o
    /// token assinado é a autorização, como a URL pré-assinada do S3. Só faz sentido com container
    /// local; em produção, com S3, os links nem apontam para cá.
    /// </summary>
    public static RouteGroupBuilder MapLocalBlobEndpoints(this IEndpointRouteBuilder endpoints, string pattern)
    {
        var group = endpoints.MapGroup(pattern);

        group.MapGet("/{token}", async (string token, HttpContext context, LocalBlobLinks links, IBlobContainers containers) =>
        {
            if (!links.TryRead(token, out var link) || link!.Method != "GET")
            {
                return Results.NotFound();
            }

            var blob = await containers.Get(link.Container).Store.OpenReadAsync(link.Key, context.RequestAborted);
            if (blob is null)
            {
                return Results.NotFound();
            }

            if (link.ContentDisposition is { } disposition)
            {
                context.Response.Headers.ContentDisposition = disposition;
            }

            context.Response.Headers.CacheControl = "private, max-age=300";
            return Results.Stream(
                blob.Content,
                link.ContentType ?? blob.Info.ContentType,
                lastModified: blob.Info.LastModified,
                entityTag: blob.Info.ETag is { } etag ? EntityTagHeaderValue.Parse(etag) : null,
                enableRangeProcessing: true);
        });

        group.MapPut("/{token}", async (string token, HttpContext context, LocalBlobLinks links, IBlobContainers containers, IOptions<LocalBlobLinkOptions> options) =>
        {
            if (!links.TryRead(token, out var link) || link!.Method != "PUT")
            {
                return Results.NotFound();
            }

            // Como no S3: o tipo assinado é o único aceito.
            if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var sent)
                || !MediaTypeHeaderValue.TryParse(link.ContentType, out var signed)
                || !sent.MediaType.Equals(signed.MediaType, StringComparison.OrdinalIgnoreCase))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            {
                limit.MaxRequestBodySize = options.Value.MaxUploadBytes;
            }

            var info = await containers.Get(link.Container).Store.PutAsync(
                link.Key,
                context.Request.Body,
                new BlobWriteOptions(link.ContentType!),
                context.RequestAborted);
            context.Response.Headers.ETag = info.ETag;
            return Results.Ok();
        });

        return group;
    }
}
