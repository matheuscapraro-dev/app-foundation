using System.Diagnostics;
using Foundation.Application;

namespace Foundation.Identity;

/// <summary>
/// Registra eventos de segurança com IP, navegador e trace da requisição. Só adiciona ao contexto:
/// grava junto com a mudança que o caso de uso está fazendo.
/// </summary>
public sealed class SecurityLog(IIdentityDbContext db, IClientInfo clientInfo, TimeProvider timeProvider)
{
    public void Record(string type, Guid? userId, Guid? tenantId, string? detail = null) =>
        db.SecurityEvents.Add(SecurityEvent.Record(
            type,
            userId,
            tenantId,
            detail,
            clientInfo.IpAddress,
            clientInfo.UserAgent,
            Activity.Current?.TraceId.ToString(),
            timeProvider.GetUtcNow()));
}
