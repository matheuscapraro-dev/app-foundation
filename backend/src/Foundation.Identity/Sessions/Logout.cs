using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <param name="AuthMethod">Como a sessão encerrada tinha entrado (<c>password</c> ou a chave do provedor).</param>
/// <param name="IdTokenHint">O id_token do login no provedor, para a saída coordenada.</param>
public sealed record EndedSession(string? AuthMethod, string? IdTokenHint);

public static class Logout
{
    public sealed record Command : ICommand<Result<EndedSession>>;

    public sealed class Handler(IIdentityDbContext db, ISessionUser currentUser, SessionManager sessions)
        : ICommandHandler<Command, Result<EndedSession>>
    {
        public async ValueTask<Result<EndedSession>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (currentUser.SessionId is not { } sessionId)
            {
                return new EndedSession(AuthMethod: null, IdTokenHint: null);
            }

            var ended = await db.Sessions.AsNoTracking()
                .Where(session => session.Id == sessionId)
                .Select(session => new EndedSession(session.AuthMethod, session.ExternalIdTokenHint))
                .FirstOrDefaultAsync(cancellationToken);

            await sessions.RevokeAsync(sessionId, cancellationToken);
            return ended ?? new EndedSession(AuthMethod: null, IdTokenHint: null);
        }
    }
}
