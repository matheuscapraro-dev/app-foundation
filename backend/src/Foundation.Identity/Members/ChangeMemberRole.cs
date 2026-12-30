using FluentValidation;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>Muda o papel de alguém da equipe. A regra de quem pode mexer em quem está em <see cref="Membership"/>.</summary>
public static class ChangeMemberRole
{
    /// <summary>O corpo da requisição; a pessoa vem do endereço.</summary>
    public sealed record Input(Role Role);

    public sealed record Command(Guid UserId, Role Role) : ICommand<Result<MemberResponse>>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(command => command.Role).IsInEnum().WithName("Papel");
    }

    public sealed class Handler(IIdentityDbContext db, ISessionUser currentUser, SessionManager sessions, SecurityLog securityLog)
        : ICommandHandler<Command, Result<MemberResponse>>
    {
        public async ValueTask<Result<MemberResponse>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (currentUser.Role is not { } actorRole)
            {
                return AuthErrors.NotAuthenticated;
            }

            var membership = await db.Memberships.FirstOrDefaultAsync(candidate => candidate.UserId == command.UserId, cancellationToken);
            if (membership is null)
            {
                return MemberErrors.NotFound;
            }

            var owners = await db.Memberships.CountAsync(candidate => candidate.Role == Role.Owner, cancellationToken);
            var changed = membership.ChangeRole(command.Role, actorRole, owners);
            if (changed.IsFailure)
            {
                return changed.Error;
            }

            securityLog.Record(SecurityEventTypes.MemberRoleChanged, command.UserId, currentUser.TenantId, command.Role.ToString());
            await db.SaveChangesAsync(cancellationToken);
            await sessions.ForgetAsync(command.UserId, cancellationToken);

            var user = await db.Users.AsNoTracking().FirstAsync(candidate => candidate.Id == command.UserId, cancellationToken);
            return new MemberResponse(user.Id, user.Name, user.Email, membership.Role, membership.CreatedAt, user.Id == currentUser.UserId);
        }
    }
}
