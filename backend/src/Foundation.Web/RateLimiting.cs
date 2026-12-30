using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Foundation.Application;

namespace Foundation.Web;

public static class RateLimitPolicies
{
    /// <summary>Login, cadastro e afins: por IP, com <see cref="RateLimitOptions.AuthPermitsPerMinute"/>.</summary>
    public const string Auth = "auth";
}

/// <summary>
/// Chaves de partição para as políticas do app. A pessoa e a empresa vêm do <see cref="IUserContext"/>
/// da requisição, então valem com qualquer forma de autenticação.
/// </summary>
public static class RateLimitPartitions
{
    /// <summary>Por pessoa logada; sem login, por IP.</summary>
    public static string ByUserOrIp(HttpContext context) =>
        UserContext(context)?.UserId is { } userId ? $"user:{userId}" : ByIp(context);

    /// <summary>Por empresa da sessão; sem empresa, como <see cref="ByUserOrIp"/>.</summary>
    public static string ByTenantOrUser(HttpContext context) =>
        UserContext(context)?.TenantId is { } tenantId ? $"tenant:{tenantId}" : ByUserOrIp(context);

    /// <summary>Pelo IP do cliente (já corrigido pelos cabeçalhos dos proxies confiáveis).</summary>
    public static string ByIp(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
    }

    private static IUserContext? UserContext(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.RequestServices.GetService<IUserContext>();
    }
}

internal static class RateLimiting
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Limites em memória, por instância. Com várias instâncias o limite efetivo é multiplicado;
    /// nesse ponto vale mover o limite para a borda (CDN/proxy) ou para um limitador distribuído.
    /// </summary>
    public static IServiceCollection AddPlatformRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>((limiter, configured) =>
        {
            var limits = configured.Value;
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = WriteRejectionAsync;

            // Os dois valem juntos: o de cada pessoa (ou IP) e o da empresa inteira.
            limiter.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    TokenBucket(RateLimitPartitions.ByUserOrIp(context), limits.GlobalPermitsPerMinute)),
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    UserContext(context)?.TenantId is { } tenantId
                        ? TokenBucket($"tenant:{tenantId}", limits.TenantPermitsPerMinute)
                        : RateLimitPartition.GetNoLimiter(string.Empty)));

            limiter.AddPolicy(RateLimitPolicies.Auth, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    RateLimitPartitions.ByIp(context),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limits.AuthPermitsPerMinute,
                        Window = Window,
                        QueueLimit = 0,
                    }));
        });

        return services;
    }

    // Balde que enche a cada 10 s: aguenta um pico de até um minuto de cota e volta aos poucos.
    private static RateLimitPartition<string> TokenBucket(string partition, int permitsPerMinute) =>
        RateLimitPartition.GetTokenBucketLimiter(partition, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = permitsPerMinute,
            TokensPerPeriod = Math.Max(1, permitsPerMinute / 6),
            ReplenishmentPeriod = TimeSpan.FromSeconds(10),
            QueueLimit = 0,
        });

    private static IUserContext? UserContext(HttpContext context) => context.RequestServices.GetService<IUserContext>();

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var value) ? value : Window;
        context.HttpContext.Response.Headers.RetryAfter =
            ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

        var (code, detail) = HttpErrorCodes.ForStatus(StatusCodes.Status429TooManyRequests);
        await context.HttpContext.WriteProblemAsync(StatusCodes.Status429TooManyRequests, code, detail);
    }
}
