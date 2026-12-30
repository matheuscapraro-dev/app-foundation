using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Foundation.Storage.Hosting;

/// <summary>
/// Confere que o container responde e aceita a credencial: pede o cabeçalho de uma chave que não
/// existe. Barato (no R2, uma operação classe B) e sem gravar nada.
/// </summary>
internal sealed class BlobContainerHealthCheck(IBlobContainers containers, string container) : IHealthCheck
{
    private static readonly BlobKey Probe = BlobKey.From("health/probe");

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await containers.Get(container).Store.GetInfoAsync(Probe, cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (BlobStoreException exception)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, $"Storage '{container}': {exception.Kind}.", exception);
        }
    }
}

public static class BlobHealthCheckExtensions
{
    public static IHealthChecksBuilder AddBlobContainer(this IHealthChecksBuilder builder, string container, IEnumerable<string>? tags = null) =>
        builder.Add(new HealthCheckRegistration(
            $"storage-{container}",
            provider => new BlobContainerHealthCheck(provider.GetRequiredService<IBlobContainers>(), container),
            HealthStatus.Unhealthy,
            tags,
            timeout: TimeSpan.FromSeconds(10)));
}
