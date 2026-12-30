using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using TemplateApp.Application.Help;
using TemplateApp.Application.Identity;
using TemplateApp.Application.Notes;
using TemplateApp.Application.Notifications;
using Foundation.Application;
using Foundation.Help;
using Foundation.Identity;
using Foundation.Notes;
using Foundation.Notifications;

namespace TemplateApp.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registra validadores, serviços de aplicação e handlers de eventos de domínio. Os handlers de
    /// comando/consulta são registrados pelo gerador do Mediator, na API.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        // Mensagens padrão do FluentValidation em português.
        ValidatorOptions.Global.LanguageManager.Culture = CultureInfo.GetCultureInfo("pt-BR");
        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);

        // Conta, sessões, equipe e convites (com o e-mail de convite) vêm da plataforma; o app diz as
        // permissões de cada papel e como nasce uma empresa.
        services.AddFoundationIdentity();
        services.AddSingleton<IRolePermissions, RolePermissions>();
        services.AddScoped<ITenantProvisioner, TenantProvisioning>();

        // Os avisos são da plataforma; o app diz os tipos dele e escreve o texto de cada um.
        services.AddAppNotificationKinds();
        services.AddScoped<INotificationRenderer, AppNotificationRenderer>();

        // As notas (e os arquivos delas) são da plataforma; o app diz em que registros elas existem e quem
        // lê e escreve em cada um.
        services.AddScoped<INoteTargets, AppNoteTargets>();

        // Os primeiros passos da ajuda, na ordem em que aparecem; cada um sabe pelos dados se está pronto.
        services.AddSetupStep<TeamSetupStep>();
        services.AddSetupStep<LabelsSetupStep>();

        // O cérebro é da plataforma; o app diz os tipos de assunto, os eventos que disparam e as ações.

        // Reações a eventos de domínio: toda classe que implementa IDomainEventHandler<T>.
        foreach (var type in assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false }))
        {
            foreach (var handlerInterface in type.GetInterfaces().Where(IsDomainEventHandler))
            {
                services.AddScoped(handlerInterface, type);
            }
        }

        return services;
    }

    private static bool IsDomainEventHandler(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IDomainEventHandler<>);
}
