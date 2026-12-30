using Foundation.Domain;


namespace Foundation.Identity;

/// <summary>
/// Trilha do que acontece com o acesso (logins, senhas, vínculos, sessões, convites), para
/// investigar um incidente. Fica fora do filtro de empresa: um login acontece antes de haver empresa.
/// </summary>
[NotAudited]
public sealed class SecurityEvent : Entity
{
    public const int MaxTypeLength = 60;
    public const int MaxDetailLength = 500;

    private SecurityEvent()
    {
    }

    public string Type { get; private set; } = null!;

    public Guid? UserId { get; private set; }

    public Guid? TenantId { get; private set; }

    public string? IpAddress { get; private set; }

    public string? UserAgent { get; private set; }

    public string? TraceId { get; private set; }

    /// <summary>Contexto curto, sem dado sensível (ex.: o provedor, o motivo da recusa).</summary>
    public string? Detail { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static SecurityEvent Record(
        string type,
        Guid? userId,
        Guid? tenantId,
        string? detail,
        string? ipAddress,
        string? userAgent,
        string? traceId,
        DateTimeOffset now) => new()
        {
            Type = type,
            UserId = userId,
            TenantId = tenantId,
            Detail = Truncate(detail, MaxDetailLength),
            IpAddress = Truncate(ipAddress, Session.MaxIpAddressLength),
            UserAgent = Truncate(userAgent, Session.MaxUserAgentLength),
            TraceId = traceId,
            OccurredAt = now,
        };

    private static string? Truncate(string? value, int maxLength) =>
        value is { Length: > 0 } ? value[..Math.Min(value.Length, maxLength)] : null;
}

/// <summary>
/// Nomes dos eventos de segurança da identidade. Ficam gravados; não renomear. O app grava os dele
/// (mesmo formato, <c>assunto.acontecimento</c>) pelo mesmo <c>SecurityLog</c>.
/// </summary>
public static class SecurityEventTypes
{
    public const string LoginSucceeded = "login.succeeded";
    public const string LoginFailed = "login.failed";
    public const string Registered = "account.registered";
    public const string IdentityLinked = "identity.linked";
    public const string SessionRevoked = "session.revoked";
    public const string OtherSessionsRevoked = "session.others_revoked";
    public const string SessionEndedByProvider = "session.ended_by_provider";
    public const string TenantSwitched = "tenant.switched";
    public const string OrganizationLinked = "tenant.organization_linked";
    public const string InvitationCreated = "invitation.created";
    public const string InvitationAccepted = "invitation.accepted";
    public const string InvitationRevoked = "invitation.revoked";
    public const string InvitationResent = "invitation.resent";
    public const string MemberRoleChanged = "member.role_changed";
    public const string MemberRemoved = "member.removed";

    /// <summary>A pessoa entrou na empresa por outro app (a equipe é da empresa); o detalhe diz o papel e o app.</summary>
    public const string MemberAdded = "member.added";
}
