using FluentValidation;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// Convida alguém para a equipe. Exige e-mail confirmado de quem convida (o convite sai em nome
/// dela) e as mesmas regras de papel de <see cref="Membership.CanManage"/>.
/// </summary>
public static class InviteMember
{
    public sealed record Command(string Email, Role Role) : ICommand<Result<InvitationResponse>>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(command => command.Email).NotEmpty().EmailAddress().MaximumLength(User.MaxEmailLength).WithName("E-mail");
            RuleFor(command => command.Role).IsInEnum().WithName("Papel");
        }
    }

    public sealed class Handler(
        IIdentityDbContext db,
        ISessionUser currentUser,
        SecurityLog securityLog,
        TimeProvider timeProvider)
        : ICommandHandler<Command, Result<InvitationResponse>>
    {
        public async ValueTask<Result<InvitationResponse>> Handle(Command command, CancellationToken cancellationToken)
        {
            var inviter = currentUser.UserId is { } userId ? await db.Users.FindAsync([userId], cancellationToken) : null;
            if (inviter is null || currentUser.Role is not { } actorRole)
            {
                return AuthErrors.NotAuthenticated;
            }

            if (!inviter.IsEmailVerified)
            {
                return AuthErrors.EmailNotVerified;
            }

            if (!Membership.CanManage(actorRole, command.Role))
            {
                return MemberErrors.CannotManageRole;
            }

            var email = User.NormalizeEmail(command.Email);
            var alreadyMember = await (
                from membership in db.Memberships
                join user in db.Users on membership.UserId equals user.Id
                where user.Email == email
                select membership.Id).AnyAsync(cancellationToken);
            if (alreadyMember)
            {
                return MemberErrors.AlreadyMember;
            }

            var now = timeProvider.GetUtcNow();
            var pending = await db.Invitations.AnyAsync(
                invitation => invitation.Email == email && invitation.Status == InvitationStatus.Pending && invitation.ExpiresAt > now,
                cancellationToken);
            if (pending)
            {
                return MemberErrors.AlreadyInvited;
            }

            var created = Invitation.Create(email, command.Role, inviter.Id, now);
            db.Invitations.Add(created);
            securityLog.Record(SecurityEventTypes.InvitationCreated, inviter.Id, currentUser.TenantId, $"{email}:{command.Role}");
            await db.SaveChangesAsync(cancellationToken);

            return new InvitationResponse(created.Id, created.Email, created.Role, inviter.Name, created.CreatedAt, created.ExpiresAt, Expired: false);
        }
    }
}
