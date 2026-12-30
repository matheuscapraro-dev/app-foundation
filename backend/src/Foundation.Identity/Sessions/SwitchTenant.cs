using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// Passa a trabalhar em outra empresa da pessoa. Abre uma sessão nova (com o mesmo horário de
/// login) e encerra a atual: o token de uma empresa nunca vale para outra.
/// </summary>
public static class SwitchTenant
{
    public sealed record Command(Guid TenantId) : ICommand<Result<AuthSession>>;

    public sealed class Handler(
        IIdentityDbContext db,
        ISessionUser currentUser,
        SignInService signIn,
        SessionManager sessions,
        SecurityLog securityLog)
        : ICommandHandler<Command, Result<AuthSession>>
    {
        public async ValueTask<Result<AuthSession>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (currentUser is not { UserId: { } userId, SessionId: { } sessionId })
            {
                return AuthErrors.NotAuthenticated;
            }

            var isMember = await db.Memberships
                .IgnoreQueryFilters(QueryFilters.TenantOnly)
                .AnyAsync(membership => membership.UserId == userId && membership.TenantId == command.TenantId, cancellationToken);
            var current = await sessions.FindOriginAsync(sessionId, cancellationToken);
            var user = await db.Users.FindAsync([userId], cancellationToken);
            if (!isMember || current is null || user is null)
            {
                return AuthErrors.TenantUnavailable;
            }

            securityLog.Record(SecurityEventTypes.TenantSwitched, userId, command.TenantId);
            var switched = await signIn.SignInAsync(
                user,
                current.AuthMethod,
                command.TenantId,
                cancellationToken,
                current.AuthenticatedAt,
                current.ExternalSession);
            if (switched.IsSuccess)
            {
                await sessions.RevokeAsync(sessionId, cancellationToken);
            }

            return switched;
        }
    }
}
