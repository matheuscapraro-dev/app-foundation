using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Foundation.Application;

namespace Foundation.Identity;

public static class IdentityDependencyInjection
{
    /// <summary>
    /// Os serviços da identidade (sessões, login, trilha, convites), as opções da seção <c>Auth</c>,
    /// os validadores e as reações aos eventos dela. O app registra o contexto como
    /// <see cref="IIdentityDbContext"/>, quem está logado (<see cref="ISessionUser"/>),
    /// <see cref="IRolePermissions"/> e <see cref="ITenantProvisioner"/>; <see cref="IRealtimeCursor"/> e
    /// <see cref="IAppAccessDirectory"/> são opcionais. O convite sai pelo e-mail padrão (o <c>IEmailSender</c> do app, com o nome e o
    /// endereço da seção <c>App</c>), salvo se o app registrar o seu <see cref="IInvitationMailer"/>. Os casos de uso
    /// entram pelo gerador do Mediator do app: inclua <c>typeof(IdentityDependencyInjection)</c> em
    /// <c>Assemblies</c>, e o do domínio (<c>typeof(User).Assembly</c>) no <c>AddDomainEventOutbox</c>, onde moram os eventos.
    /// </summary>
    public static IServiceCollection AddFoundationIdentity(this IServiceCollection services)
    {
        services.AddOptions<AuthOptions>()
            .BindConfiguration(AuthOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddMemoryCache();
        services.AddValidatorsFromAssembly(typeof(IdentityDependencyInjection).Assembly, includeInternalTypes: true);

        services.TryAddScoped<SessionManager>();
        services.TryAddScoped<AccessTokenIdentityResolver>();
        services.TryAddScoped<SignInService>();
        services.TryAddScoped<SecurityLog>();
        services.TryAddScoped<InvitationAcceptance>();
        services.TryAddSingleton<TenantOrganizationCache>();
        services.TryAddScoped<ITenantOrganizations, TenantOrganizations>();
        services.TryAddSingleton<IRealtimeCursor, NoRealtimeCursor>();
        services.TryAddSingleton<IAppAccessDirectory, NoAppAccessDirectory>();
        services.TryAddSingleton<IEcosystemApps, NoEcosystemApps>();

        services.AddOptions<AppOptions>()
            .BindConfiguration(AppOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.TryAddScoped<IInvitationMailer, EmailInvitationMailer>();

        services.AddScoped<IDomainEventHandler<AccessReviewRequested>, AppAccessReview>();
        services.AddScoped<IDomainEventHandler<InvitationSent>, InvitationEmailSender>();
        return services;
    }
}
