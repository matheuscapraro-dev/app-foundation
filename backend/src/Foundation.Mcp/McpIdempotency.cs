using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Foundation.Identity;

namespace Foundation.Mcp;

/// <summary>
/// Uma chamada de ferramenta com o cabeçalho <c>Idempotency-Key</c> (rascunho httpapi-idempotency-key-header
/// da IETF) roda uma vez só: a mesma chave, da mesma pessoa, na mesma empresa e na mesma ferramenta, recebe
/// o resultado guardado em vez de gravar de novo. É o que quem coordena (um pedido aprovado que chega duas
/// vezes porque a rede repetiu ou quem chamou caiu no meio) precisa para não duplicar uma escrita.
/// </summary>
/// <remarks>
/// Guarda no <see cref="IDistributedCache"/> por <see cref="Window"/>. Sem um registrado pelo app, vale o da
/// memória (uma instância, perde no restart); com um compartilhado, vale entre instâncias. Resultado com erro
/// não é guardado: quem chamou pode tentar de novo com a mesma chave.
/// </remarks>
internal static class McpIdempotency
{
    public const string Header = "Idempotency-Key";

    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <summary>Chave maior que isso não é chave, é carga: a chamada é recusada.</summary>
    private const int MaxKeyLength = 200;

    /// <summary>
    /// Duas chamadas com a mesma chave ao mesmo tempo esperam uma pela outra. Um conjunto fixo de travas,
    /// escolhidas pelo hash da chave, para não acumular uma por chave.
    /// </summary>
    private static readonly SemaphoreSlim[] Gates = [.. Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1))];

    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Filter(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (request, cancellationToken) =>
        {
            var services = request.Services;
            var key = services?.GetService<IHttpContextAccessor>()?.HttpContext?.Request.Headers[Header].ToString();
            if (services is null || string.IsNullOrEmpty(key))
            {
                return await next(request, cancellationToken);
            }

            if (key.Length > MaxKeyLength)
            {
                throw new McpException($"O cabeçalho {Header} aceita até {MaxKeyLength} caracteres.");
            }

            var user = services.GetRequiredService<ISessionUser>();
            var entry = EntryOf(user, request.Params?.Name, key);
            var cache = services.GetRequiredService<IDistributedCache>();
            var gate = Gates[(int)(BitConverter.ToUInt32(entry) % (uint)Gates.Length)];

            await gate.WaitAsync(cancellationToken);
            try
            {
                var cacheKey = "foundation-mcp-idempotency:" + Convert.ToHexStringLower(entry);
                if (await cache.GetAsync(cacheKey, cancellationToken) is { } saved)
                {
                    return JsonSerializer.Deserialize<CallToolResult>(saved, McpJsonUtilities.DefaultOptions)!;
                }

                var result = await next(request, cancellationToken);
                if (result.IsError != true)
                {
                    await cache.SetAsync(
                        cacheKey,
                        JsonSerializer.SerializeToUtf8Bytes(result, McpJsonUtilities.DefaultOptions),
                        new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = Window },
                        cancellationToken);
                }

                return result;
            }
            finally
            {
                gate.Release();
            }
        };

    /// <summary>A chave vale só para quem a mandou: a mesma chave de outra pessoa ou outra empresa é outra chamada.</summary>
    private static byte[] EntryOf(ISessionUser user, string? tool, string key) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{user.TenantId}\n{user.UserId}\n{tool}\n{key}"));
}
