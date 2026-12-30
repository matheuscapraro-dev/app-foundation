using System.Diagnostics.Metrics;

namespace Foundation.Identity;

/// <summary>As métricas do acesso. A fonte segue o prefixo da plataforma e entra sozinha na telemetria.</summary>
public static class IdentityTelemetry
{
    public const string Name = "Foundation.Identity";

    /// <summary>Marca do trace com o jeito como a pessoa entrou (a chave do provedor).</summary>
    public const string AuthMethodTag = "foundation.auth.method";

    private static readonly Meter Meter = new(Name);

    internal static readonly Counter<long> LoginAttempts =
        Meter.CreateCounter<long>("foundation.auth.login_attempts", description: "Tentativas de login por resultado.");
}
