using FluentValidation;
using Mediator;
using Microsoft.Extensions.Options;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// Conclui o cadastro de quem entrou por um provedor externo pela primeira vez, sem convite: cria a
/// conta já vinculada, a empresa e o funil padrão. A identidade vem guardada pela API (protegida e
/// com prazo), nunca do corpo da requisição.
/// </summary>
public static class CompleteExternalSignup
{
    /// <param name="ExternalSession">A sessão no provedor, para a saída coordenada.</param>
    public sealed record Command(ExternalIdentityInfo Identity, string CompanyName, ExternalSession? ExternalSession = null)
        : ICommand<Result<AuthSession>>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() =>
            RuleFor(command => command.CompanyName)
                .NotEmpty()
                .MaximumLength(TenantBase.MaxNameLength)
                .WithName("Nome da empresa");
    }

    public sealed class Handler(
        IIdentityDbContext db,
        SignInService signIn,
        SecurityLog securityLog,
        ITenantProvisioner tenants,
        IOptions<AuthOptions> options,
        TimeProvider timeProvider)
        : ICommandHandler<Command, Result<AuthSession>>
    {
        public async ValueTask<Result<AuthSession>> Handle(Command command, CancellationToken cancellationToken)
        {
            var identity = command.Identity;
            if (!options.Value.MayCreateCompany(identity))
            {
                return AuthErrors.SignupDisabled;
            }

            if (identity.Email is not { Length: > 0 } email)
            {
                return AuthErrors.ExternalEmailMissing;
            }

            // Entre o login e este passo alguém pode ter criado a conta (outra aba, um convite).
            if (await db.FindByExternalIdentityAsync(identity, cancellationToken) is not null
                || await db.EmailInUseAsync(email, cancellationToken))
            {
                return AuthErrors.EmailInUse;
            }

            // A organização é a empresa em todos os apps: se ela já tem empresa aqui, a entrada é por convite.
            if (identity.OrganizationId is { Length: > 0 } organizationId
                && await db.OrganizationInUseAsync(organizationId, cancellationToken))
            {
                return AuthErrors.CompanyAlreadyUsesApp;
            }

            var owner = User.CreateFromExternal(identity, email, identity.EmailVerified, timeProvider.GetUtcNow());
            db.Users.Add(owner);
            // A empresa e o que vem com ela são do app; o dono, da identidade.
            var tenant = tenants.Provision(command.CompanyName);
            db.Memberships.Add(Membership.Create(tenant.Id, owner.Id, Role.Owner));
            securityLog.Record(SecurityEventTypes.Registered, owner.Id, tenant.Id, identity.Provider);
            if (identity.OrganizationId is { Length: > 0 } organization && tenant.LinkOrganization(organization))
            {
                securityLog.Record(SecurityEventTypes.OrganizationLinked, owner.Id, tenant.Id, organization);
            }
            return await signIn.SignInAsync(
                owner,
                identity.Provider,
                tenant.Id,
                cancellationToken,
                externalSession: command.ExternalSession);
        }
    }
}
