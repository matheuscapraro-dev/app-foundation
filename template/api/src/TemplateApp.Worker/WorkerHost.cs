using TemplateApp.Application;
using TemplateApp.Application.Abstractions;
using TemplateApp.Infrastructure;
using TemplateApp.Infrastructure.Observability;
using Foundation.Application;
using Foundation.Identity;

namespace TemplateApp.Worker;

/// <summary>
/// O processo de trabalho em segundo plano: entrega os eventos da outbox (que mandam os convites por
/// e-mail e registram o acesso no provedor de identidade), manda o e-mail dos avisos não lidos, limpa o stream antigo, cuida do índice da busca, roda o cérebro e, com o barramento, entrega as mensagens da outbox e aplica a equipe que os outros apps contam. Não atende HTTP. Usa as mesmas camadas da API; o que
/// muda é só esta composição. Pode rodar em mais de uma instância. Trabalho novo em segundo plano
/// entra como serviço na Infrastructure e é ligado aqui.
/// </summary>
internal static class WorkerHost
{
    public const string ServiceName = "templateapp-worker";

    public static IHost Build(string[] args, Action<HostApplicationBuilder>? configure = null)
    {
        var builder = Host.CreateApplicationBuilder(args);
        configure?.Invoke(builder);

        builder.AddAppTelemetry(ServiceName);
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddOutboxProcessing();
        builder.Services.AddNotificationEmails();
        builder.Services.AddRealtimePruning();
        builder.Services.AddFileJanitor();
        builder.Services.AddSearchMaintenance();
        builder.Services.AddAuditMaintenance();
        builder.Services.AddBusProcessing(builder.Configuration);

        builder.Services.AddScoped<BackgroundIdentity>();
        builder.Services.AddScoped<ICurrentUser>(provider => provider.GetRequiredService<BackgroundIdentity>());
        builder.Services.AddScoped<IClientInfo>(provider => provider.GetRequiredService<BackgroundIdentity>());

        return builder.Build();
    }
}

/// <summary>
/// Aqui ninguém está logado: o que o worker grava fica sem autor (CreatedBy/UpdatedBy nulos). Quem causou
/// o evento que ele trata viaja com o evento (<see cref="ActorScope"/>), e a auditoria guarda essa causa; a
/// passada automática do app se apresenta pelo nome (<c>ActorScope.Assume(ActorStamp.Routine("..."))</c>). A
/// empresa de cada trabalho vem da mensagem processada, via <see cref="ITenantContext"/>.
/// </summary>
internal sealed class BackgroundIdentity : ICurrentUser, IClientInfo
{
    public bool IsAuthenticated => false;

    public Guid? UserId => null;

    public Guid? TenantId => null;

    public Guid? SessionId => null;

    public Role? Role => null;

    public DateTimeOffset? AuthenticatedAt => null;

    public string? IpAddress => null;

    public string? UserAgent => null;
}
