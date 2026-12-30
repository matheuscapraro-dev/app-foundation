using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// O único lugar que abre uma sessão: login por senha, por provedor externo, cadastro, convite
/// aceito e troca de empresa passam todos por aqui. Escolhe a empresa, emite a sessão, registra o
/// evento de segurança, grava e devolve o "quem sou eu".
/// </summary>
public sealed class SignInService(
    IIdentityDbContext db,
    SessionManager sessions,
    SecurityLog securityLog,
    IRealtimeCursor realtime,
    IRolePermissions permissions,
    TimeProvider timeProvider)
{
    /// <param name="preferredTenantId">
    /// Empresa em que entrar, se a pessoa participar dela (convite aceito, troca de empresa). Sem
    /// ela, entra na última usada ou na mais antiga.
    /// </param>
    /// <param name="authenticatedAt">Quando a pessoa provou quem é; nulo é agora.</param>
    public async Task<Result<AuthSession>> SignInAsync(
        User user,
        string authMethod,
        Guid? preferredTenantId,
        CancellationToken cancellationToken,
        DateTimeOffset? authenticatedAt = null,
        ExternalSession? externalSession = null)
    {
        // Toda entrada (cadastro e convite também passam por aqui) confere o acesso ao app no Foundation
        // ID, inclusive a recusada por falta de empresa: aí o acesso sai.
        user.RequestAccessReview();

        var tenantIds = await db.Memberships
            .IgnoreQueryFilters(QueryFilters.TenantOnly)
            .Where(membership => membership.UserId == user.Id)
            .OrderBy(membership => membership.CreatedAt)
            .Select(membership => membership.TenantId)
            .ToListAsync(cancellationToken);

        // Vínculos ainda não gravados (cadastro, convite aceito agora) também valem.
        tenantIds.AddRange(db.Memberships.Local
            .Where(membership => membership.UserId == user.Id && !tenantIds.Contains(membership.TenantId))
            .Select(membership => membership.TenantId));

        var tenantId = Pick(preferredTenantId, tenantIds) ?? Pick(user.LastTenantId, tenantIds) ?? tenantIds.FirstOrDefault();
        if (tenantId == Guid.Empty)
        {
            securityLog.Record(SecurityEventTypes.LoginFailed, user.Id, tenantId: null, "no_membership");
            await db.SaveChangesAsync(cancellationToken);
            return AuthErrors.NoMembership;
        }

        var now = timeProvider.GetUtcNow();
        user.RegisterSuccessfulLogin(now);
        user.RememberTenant(tenantId);
        var session = sessions.Issue(user.Id, tenantId, authMethod, authenticatedAt ?? now, externalSession);
        securityLog.Record(SecurityEventTypes.LoginSucceeded, user.Id, tenantId, authMethod);
        await db.SaveChangesAsync(cancellationToken);

        IdentityTelemetry.LoginAttempts.Add(1, new KeyValuePair<string, object?>("result", "success"));
        Activity.Current?.SetTag(IdentityTelemetry.AuthMethodTag, authMethod);

        var me = await db.LoadCurrentUserAsync(realtime, permissions, user.Id, tenantId, cancellationToken);
        return me.IsSuccess ? new AuthSession(session, me.Value) : me.Error;
    }

    private static Guid? Pick(Guid? candidate, List<Guid> tenantIds) =>
        candidate is { } id && tenantIds.Contains(id) ? id : null;
}
