using FluentValidation;
using Mediator;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// Aceita o convite pelo link, logada: a pessoa entra na empresa com a conta atual e sai com uma
/// sessão na empresa que convidou. Sem login, entra antes pelo provedor de identidade (com o link do convite),
/// que cria a conta se for preciso, e volta já aceitando.
/// </summary>
public static class AcceptInvitation
{
    public sealed record Command(string Token) : ICommand<Result<AuthSession>>
    {
        public override string ToString() => nameof(AcceptInvitation);
    }

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(command => command.Token).NotEmpty().MaximumLength(128).WithName("Link");
    }

    public sealed class Handler(
        IIdentityDbContext db,
        ISessionUser currentUser,
        InvitationAcceptance invitations,
        SignInService signIn,
        SessionManager sessions,
        TimeProvider timeProvider)
        : ICommandHandler<Command, Result<AuthSession>>
    {
        public async ValueTask<Result<AuthSession>> Handle(Command command, CancellationToken cancellationToken)
        {
            var invitation = await invitations.FindAcceptableAsync(command.Token, cancellationToken);
            if (invitation is null)
            {
                return MemberErrors.InvitationInvalid;
            }

            if (currentUser is not { UserId: { } userId, SessionId: { } sessionId })
            {
                return MemberErrors.InvitationLoginRequired;
            }

            var now = timeProvider.GetUtcNow();
            var user = await db.Users.FindAsync([userId], cancellationToken);
            if (user is null)
            {
                return AuthErrors.NotAuthenticated;
            }

            var current = await sessions.FindOriginAsync(sessionId, cancellationToken);
            if (current is null)
            {
                return AuthErrors.NotAuthenticated;
            }

            var accepted = await invitations.AcceptAsync(invitation, user, now, cancellationToken);
            if (accepted.IsFailure)
            {
                return accepted.Error;
            }

            var session = await signIn.SignInAsync(
                user,
                current.AuthMethod,
                invitation.TenantId,
                cancellationToken,
                current.AuthenticatedAt,
                current.ExternalSession);
            if (session.IsSuccess)
            {
                // A sessão anterior era de outra empresa; a nova substitui o cookie.
                await sessions.RevokeAsync(sessionId, cancellationToken);
            }

            return session;
        }
    }
}
