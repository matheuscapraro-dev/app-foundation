using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>Encerra uma sessão da própria pessoa (outro navegador, um aparelho perdido).</summary>
public static class RevokeSession
{
    public sealed record Command(Guid SessionId) : ICommand<Result>;

    public sealed class Handler(IIdentityDbContext db, ISessionUser currentUser, SessionManager sessions, SecurityLog securityLog)
        : ICommandHandler<Command, Result>
    {
        public async ValueTask<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (currentUser.UserId is not { } userId)
            {
                return AuthErrors.NotAuthenticated;
            }

            // Sessão de outra pessoa responde como inexistente.
            var owned = await db.Sessions.AnyAsync(
                session => session.Id == command.SessionId && session.UserId == userId,
                cancellationToken);
            if (!owned)
            {
                return AuthErrors.SessionNotFound;
            }

            securityLog.Record(SecurityEventTypes.SessionRevoked, userId, currentUser.TenantId);
            await sessions.RevokeAsync(command.SessionId, cancellationToken);
            return Result.Success();
        }
    }
}
