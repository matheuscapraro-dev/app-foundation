using Mediator;
using Microsoft.Extensions.Options;
using Foundation.Domain;

namespace Foundation.Identity;

public enum ExternalLoginOutcome
{
    /// <summary>Entrou: há sessão para gravar no cookie.</summary>
    SignedIn = 1,

    /// <summary>Pessoa nova, sem convite: falta dizer o nome da empresa para concluir o cadastro.</summary>
    SignupRequired = 2,
}

public sealed record ExternalLoginResult(ExternalLoginOutcome Outcome, AuthSession? Session = null);

/// <summary>
/// O que fazer depois que o provedor de identidade provou quem é a pessoa. A validação do token (assinatura,
/// emissor, audiência, nonce) já foi feita pela API; aqui é só a decisão: entrar, aceitar um convite
/// ou pedir o nome da empresa.
/// </summary>
public static class CompleteExternalLogin
{
    /// <param name="InvitationToken">
    /// Veio do link de um convite: aceita ao entrar. Sem ele, os convites esperando pelo e-mail
    /// confirmado pelo provedor são aceitos do mesmo jeito.
    /// </param>
    /// <param name="ExternalSession">
    /// A sessão no provedor, para encerrar a do app quando o provedor avisar que a pessoa saiu e
    /// para a saída pelo app encerrar a do provedor.
    /// </param>
    public sealed record Command(
        ExternalIdentityInfo Identity,
        string? InvitationToken,
        ExternalSession? ExternalSession = null)
        : ICommand<Result<ExternalLoginResult>>;

    public sealed class Handler(
        IIdentityDbContext db,
        SignInService signIn,
        InvitationAcceptance invitations,
        SecurityLog securityLog,
        IOptions<AuthOptions> options,
        TimeProvider timeProvider)
        : ICommandHandler<Command, Result<ExternalLoginResult>>
    {
        public async ValueTask<Result<ExternalLoginResult>> Handle(Command command, CancellationToken cancellationToken)
        {
            var identity = command.Identity;
            var now = timeProvider.GetUtcNow();

            Invitation? invitation = null;
            if (command.InvitationToken is { Length: > 0 } invitationToken)
            {
                invitation = await invitations.FindAcceptableAsync(invitationToken, cancellationToken);
                if (invitation is null)
                {
                    return MemberErrors.InvitationInvalid;
                }
            }

            var found = await db.FindAccountAsync(identity, securityLog, now, cancellationToken);
            if (found.IsFailure)
            {
                return found.Error;
            }

            var user = found.Value;

            // Entrou sem o link, mas há convite para o e-mail confirmado pelo provedor: vale como o
            // link. O mais novo decide a empresa de entrada; os outros também são aceitos.
            IReadOnlyList<Invitation> waiting = [];
            if (invitation is null && identity.EmailVerified && identity.Email is { Length: > 0 } verifiedEmail)
            {
                waiting = await invitations.FindAcceptableForEmailAsync(verifiedEmail, cancellationToken);
                invitation = waiting.Count > 0 ? waiting[0] : null;
            }
            if (user is null && invitation is null)
            {
                return options.Value.MayCreateCompany(identity)
                    ? new ExternalLoginResult(ExternalLoginOutcome.SignupRequired)
                    : AuthErrors.SignupDisabled;
            }

            if (user is null && invitation is not null)
            {
                // Pessoa nova por convite. Sem e-mail do provedor, vale o convidado (o link comprova).
                var email = identity.Email is { Length: > 0 } providerEmail ? providerEmail : invitation.Email;
                var emailVerified = identity.EmailVerified
                    || string.Equals(User.NormalizeEmail(email), invitation.Email, StringComparison.Ordinal);
                if (await db.EmailInUseAsync(email, cancellationToken))
                {
                    return AuthErrors.LinkRequired;
                }

                user = User.CreateFromExternal(identity, email, emailVerified, now);
                db.Users.Add(user);
                securityLog.Record(SecurityEventTypes.Registered, user.Id, invitation.TenantId, identity.Provider);
            }

            if (user is null)
            {
                return AuthErrors.NotAuthenticated;
            }

            if (waiting.Count > 0)
            {
                // Sem o link, um convite que não serve à conta (e-mail dela diferente) não barra a
                // entrada: só não é aceito.
                Invitation? firstAccepted = null;
                foreach (var candidate in waiting)
                {
                    if ((await invitations.AcceptAsync(candidate, user, now, cancellationToken)).IsSuccess)
                    {
                        firstAccepted ??= candidate;
                    }
                }

                invitation = firstAccepted;
            }
            else if (invitation is not null)
            {
                var accepted = await invitations.AcceptAsync(invitation, user, now, cancellationToken);
                if (accepted.IsFailure)
                {
                    return accepted.Error;
                }
            }

            var session = await signIn.SignInAsync(
                user,
                identity.Provider,
                invitation?.TenantId,
                cancellationToken,
                externalSession: command.ExternalSession);
            if (session.IsFailure)
            {
                return session.Error;
            }

            // A empresa de antes da ligação com o provedor de identidade ganha a organização quando o dono entra.
            if (await db.TryLinkOrganizationAsync(session.Value.User.Tenant.Id, user.Id, identity.OrganizationId, securityLog, cancellationToken))
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return new ExternalLoginResult(ExternalLoginOutcome.SignedIn, session.Value);
        }
    }
}
