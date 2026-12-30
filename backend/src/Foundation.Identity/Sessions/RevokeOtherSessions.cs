using Mediator;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>"Sair de todos os outros aparelhos": fica só a sessão deste navegador.</summary>
public static class RevokeOtherSessions
{
    public sealed record Command : ICommand<Result>;

    public sealed class Handler(IIdentityDbContext db, ISessionUser currentUser, SessionManager sessions, SecurityLog securityLog)
        : ICommandHandler<Command, Result>
    {
        public async ValueTask<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (currentUser is not { UserId: { } userId, SessionId: { } sessionId })
            {
                return AuthErrors.NotAuthenticated;
            }

            securityLog.Record(SecurityEventTypes.OtherSessionsRevoked, userId, currentUser.TenantId);
            await db.SaveChangesAsync(cancellationToken);
            await sessions.RevokeAllAsync(userId, sessionId, cancellationToken);
            return Result.Success();
        }
    }
}
