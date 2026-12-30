using Foundation.Domain;


namespace Foundation.Identity;

/// <summary>
/// Sessão de login guardada no servidor. O navegador só carrega um token opaco em cookie httpOnly;
/// aqui fica apenas o hash dele, então revogar é apagar/invalidar a linha.
/// </summary>
[NotAudited]
public sealed class Session : Entity
{
    public const int MaxUserAgentLength = 512;
    public const int MaxIpAddressLength = 64;
    public const int MaxAuthMethodLength = 50;
    public const int MaxExternalSessionIdLength = 255;
    public const int MaxIdTokenHintLength = 8192;

    private Session()
    {
    }

    public Guid UserId { get; private set; }

    /// <summary>Empresa ativa nesta sessão. Trocar de empresa abre outra sessão.</summary>
    public Guid TenantId { get; private set; }

    /// <summary>Como a pessoa provou quem é: a chave do provedor (<c>foundation</c>). Sessões antigas podem ter <c>password</c>.</summary>
    public string AuthMethod { get; private set; } = null!;

    /// <summary>Quando a pessoa provou quem é. Trocar de empresa mantém este horário.</summary>
    public DateTimeOffset AuthenticatedAt { get; private set; }

    public string TokenHash { get; private set; } = null!;

    /// <summary>
    /// Sessão do provedor de identidade que originou esta (o <c>sid</c> do id_token). É por ela que
    /// o provedor avisa "a pessoa saiu" (logout back-channel) e esta sessão é encerrada junto.
    /// </summary>
    public string? ExternalSessionId { get; private set; }

    /// <summary>
    /// O id_token do login no provedor, mandado de volta como dica ao sair: o provedor sabe qual
    /// sessão encerrar, sem perguntar à pessoa qual conta.
    /// </summary>
    public string? ExternalIdTokenHint { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastSeenAt { get; private set; }

    /// <summary>Expiração deslizante: renova com o uso, até <see cref="AbsoluteExpiresAt"/>.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset AbsoluteExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? IpAddress { get; private set; }

    public string? UserAgent { get; private set; }

    public static Session Start(
        Guid userId,
        Guid tenantId,
        string authMethod,
        DateTimeOffset authenticatedAt,
        string tokenHash,
        DateTimeOffset now,
        TimeSpan idleTimeout,
        TimeSpan absoluteLifetime,
        string? ipAddress,
        string? userAgent,
        ExternalSession? externalSession = null)
    {
        var absoluteExpiresAt = now + absoluteLifetime;
        return new Session
        {
            UserId = userId,
            TenantId = tenantId,
            AuthMethod = authMethod,
            AuthenticatedAt = authenticatedAt,
            TokenHash = tokenHash,
            CreatedAt = now,
            LastSeenAt = now,
            AbsoluteExpiresAt = absoluteExpiresAt,
            ExpiresAt = SlideExpiry(now, idleTimeout, absoluteExpiresAt),
            IpAddress = Truncate(ipAddress, MaxIpAddressLength),
            UserAgent = Truncate(userAgent, MaxUserAgentLength),
            ExternalSessionId = Truncate(externalSession?.Id, MaxExternalSessionIdLength),
            ExternalIdTokenHint = externalSession?.IdTokenHint is { Length: <= MaxIdTokenHintLength } hint ? hint : null,
        };
    }

    public static DateTimeOffset SlideExpiry(DateTimeOffset now, TimeSpan idleTimeout, DateTimeOffset absoluteExpiresAt)
    {
        var sliding = now + idleTimeout;
        return sliding < absoluteExpiresAt ? sliding : absoluteExpiresAt;
    }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;

    private static string? Truncate(string? value, int maxLength) =>
        value is { Length: > 0 } ? value[..Math.Min(value.Length, maxLength)] : null;
}

/// <summary>
/// A sessão no provedor de identidade de onde veio um login: o <c>sid</c> (para o logout
/// back-channel) e o id_token (dica para a saída iniciada pelo app).
/// </summary>
public sealed record ExternalSession(string? Id, string? IdTokenHint);
