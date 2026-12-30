using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using TemplateApp.Application.Abstractions;
using TemplateApp.Application.Organize;
using TemplateApp.Domain.Identity;
using TemplateApp.Infrastructure.Bus;
using TemplateApp.Infrastructure.Persistence;
using TemplateApp.Infrastructure.Search;
using Foundation.Application;
using Foundation.Audit;
using Foundation.Email;
using Foundation.Files;
using Foundation.Help;
using Foundation.Identity;
using Foundation.Labels;
using Foundation.Notes;
using Foundation.Notifications;
using Foundation.Persistence;
using Foundation.Realtime;
using Foundation.Search;
using Foundation.ServiceAuth;
using Foundation.Views;
using Foundation.Storage.Hosting;
using Foundation.Storage.S3;

namespace TemplateApp.Infrastructure;

public static class DependencyInjection
{
    public const string ReadinessTag = "ready";

    /// <summary>O que o app usa mas não o tira do ar quando falta (em <c>/health/dependencies</c>).</summary>
    public const string DependenciesTag = "dependencies";

    /// <summary>O container dos arquivos do app no storage (<c>Storage:Containers:files</c>).</summary>
    public const string FilesContainer = "files";

    /// <summary>
    /// O que todo processo precisa: banco, e-mail e o registro de acesso no provedor de identidade. O trabalho em
    /// segundo plano é ligado à parte, por processo (<see cref="AddOutboxProcessing"/>).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);

        // Empresa do escopo, carimbos, escuta do banco e a outbox dos eventos de domínio (plataforma).
        // Quem age vem do ICurrentUser de cada processo (HTTP ou worker).
        services.AddFoundationPersistence(listener => listener.ApplicationName = "templateapp");
        services.AddDomainEventOutbox(
            typeof(Domain.Tenancy.Tenant).Assembly,
            typeof(User).Assembly,
            typeof(Notification).Assembly,
            typeof(StoredFile).Assembly,
            typeof(Note).Assembly,
            typeof(Label).Assembly);
        services.AddScoped<ICurrentActor>(provider => provider.GetRequiredService<ICurrentUser>());
        services.AddScoped<ISessionUser>(provider => provider.GetRequiredService<ICurrentUser>());

        services.AddDbContext<AppDbContext>((provider, options) =>
        {
            // Resolvido só no primeiro uso: gerar o OpenAPI no build não exige banco configurado.
            var connectionString = configuration.GetConnectionString(AppDbContextSetup.ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "Connection string 'Database' não configurada. Defina ConnectionStrings__Database " +
                    "(variável de ambiente) ou use `dotnet user-secrets`.");
            }

            options.UseFoundationNpgsql(connectionString);

            // Fora da produção, "o primeiro" sem ordem nem filtro é erro: o resultado ficaria a critério do
            // banco. Em produção fica só o aviso.
            if (!provider.GetRequiredService<IHostEnvironment>().IsProduction())
            {
                options.ConfigureWarnings(warnings => warnings.Throw(CoreEventId.FirstWithoutOrderByAndFilterWarning));
            }

            // A ordem importa: primeiro o tenant e os carimbos, depois as mudanças da equipe vão para a outbox
            // do barramento (com Nats:Url), e por fim os eventos de domínio vão para a outbox interna (que os
            // tira dos agregados). Interceptor do app entra entre o carimbo e a outbox de domínio.
            options.AddInterceptors(
                provider.GetRequiredService<EntityStampingInterceptor>(),
                // O que é tirado (uma nota, por exemplo) fica marcado e volta pela auditoria, não sai do banco.
                provider.GetRequiredService<SoftDeleteInterceptor>());

            options.AddInterceptors(
                provider.GetRequiredService<DomainEventOutboxInterceptor>(),
                // A auditoria por último: vê o que os outros interceptores ainda mudam.
                provider.GetRequiredService<AuditInterceptor>());
        });
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());
        services.AddScoped<IIdentityDbContext>(provider => provider.GetRequiredService<AppDbContext>());

        // A trilha de auditoria (quem mudou, quando e o quê): o que é do app está em AuditSetup.
        services.AddAppAudit();

        // E-mail transacional (convites): no log em desenvolvimento, pelo Brevo em produção.
        services.AddFoundationEmail();
        // Quem usa o app fica registrado no provedor de identidade (a página inicial do ecossistema mostra o app).

        // O stream das telas abertas (seção Realtime), no banco do app; a posição vai para o /auth/me.
        services.AddFoundationRealtime<AppDbContext>();
        // Os avisos (sino, central, preferências) nas tabelas do app; os tipos e o texto são da Application.
        services.AddFoundationNotifications<AppDbContext>();

        // Os arquivos: o storage (numa pasta em desenvolvimento e no volume do app no servidor, ou num
        // bucket S3/R2 por configuração) e o ciclo de cada arquivo enviado pela tela (seção Files).
        services.AddFoundationStorage(configuration.GetSection("Storage"))
            .AddS3()
            .AddContainer(FilesContainer, isDefault: true);
        services.AddFoundationFiles<AppDbContext>();
        // As notas da equipe sobre os registros do app, com menções (o aviso note.mention) e arquivos.
        services.AddFoundationNotes<AppDbContext>("templateapp");
        // As etiquetas, as visões salvas e a ajuda. Os escopos das etiquetas e as listas com visão são do
        // app (Application/Organize/AppLists); quem configura a empresa cuida dos grupos e das visões da equipe.
        services.AddFoundationLabels<AppDbContext>(labels =>
        {
            foreach (var scope in AppLists.LabelScopes)
            {
                labels.Scopes.Add(scope);
            }

            labels.ReadPermission = Permissions.AppUse;
            labels.WritePermission = Permissions.AppUse;
            labels.ManagePermission = Permissions.SettingsManage;
        });
        services.AddFoundationViews<AppDbContext>(views =>
        {
            foreach (var board in AppLists.ViewBoards)
            {
                views.Boards.Add(board);
            }

            views.UsePermission = Permissions.AppUse;
            views.ManageSharedPermission = Permissions.SettingsManage;
        });
        services.AddFoundationHelp<AppDbContext>();

        // A busca no que a equipe escreveu: uma fonte por tipo de conteúdo (as notas já vêm; o tipo novo
        // do app entra em Infrastructure/Search) e o modelo de embeddings da seção Search:Embeddings (sem
        // chave, a busca é só por palavras).
        services.AddFoundationSearch<AppDbContext>();
        services.AddSearchSource<NoteSearchSource>();
        services.AddScoped<IDomainEventHandler<NoteChanged>, NoteSearchIndexing>();
        services.AddScoped<IDomainEventHandler<NoteDeleted>, NoteSearchIndexing>();


        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database", tags: [ReadinessTag]);

        // O barramento (com Nats:Url). O NATS fora não tira o app do ar.
        services.AddBus(configuration, DependenciesTag);

        return services;
    }

    /// <summary>
    /// Chaves do Data Protection no banco: o estado do login pelo provedor de identidade e o cadastro em andamento
    /// abrem em qualquer instância da API.
    /// </summary>
    public static IServiceCollection AddSharedDataProtection(this IServiceCollection services, IConfiguration configuration)
    {
        // Cifradas pelo certificado de DataProtection:Certificate (entregue pela infra): quem lê só o
        // banco não abre os segredos que elas protegem.
        services.AddFoundationDataProtection<AppDbContext>(configuration, "TemplateApp");

        return services;
    }

    /// <summary>
    /// Entrega os eventos da outbox neste processo (respeitando <c>Outbox:Enabled</c>). Em produção é
    /// papel do worker; a API só liga isso em desenvolvimento, para rodar sozinha.
    /// </summary>
    public static IServiceCollection AddOutboxProcessing(this IServiceCollection services)
    {
        services.AddDomainEventProcessing<AppDbContext>(outbox => outbox.NotificationChannel = PostgresChannels.Outbox);

        return services;
    }

    /// <summary>
    /// Escuta o banco e acorda as telas conectadas a este processo quando alguém publica no stream. Só faz
    /// sentido em quem atende o stream (a API).
    /// </summary>
    public static IServiceCollection AddRealtimeFanOut(this IServiceCollection services) =>
        services.AddFoundationRealtimeFanOut();

    /// <summary>
    /// Manda o e-mail dos avisos que ficaram sem ler (respeitando <c>Notifications:Email:Enabled</c>). Em
    /// produção é papel do worker; a API só liga isso em desenvolvimento, para rodar sozinha.
    /// </summary>
    public static IServiceCollection AddNotificationEmails(this IServiceCollection services) =>
        services.AddFoundationNotificationEmails<AppDbContext>();

    /// <summary>
    /// Limpa os arquivos que ficaram para trás (envio abandonado, enviado e nunca salvo numa nota, recusado).
    /// Só no worker.
    /// </summary>
    public static IServiceCollection AddFileJanitor(this IServiceCollection services) =>
        services.AddFoundationFileJanitor<AppDbContext>();

    /// <summary>
    /// Cuida do índice da busca (com <c>Search:Maintenance:Enabled</c>): indexa o que já existia, calcula
    /// os vetores que faltam e tira o que sumiu sem evento. Papel do worker.
    /// </summary>
    public static IServiceCollection AddSearchMaintenance(this IServiceCollection services) =>
        services.AddFoundationSearchMaintenance();

    /// <summary>
    /// Mede a trilha de auditoria para o painel Auditoria do Grafana (seção Audit:Maintenance). A
    /// trilha fica guardada para sempre: nenhum prazo é configurado. Papel do worker.
    /// </summary>
    public static IServiceCollection AddAuditMaintenance(this IServiceCollection services) =>
        services.AddFoundationAuditMaintenance();

    /// <summary>Apaga do stream das telas o que passou do prazo de retomada (seção Realtime). Só no worker.</summary>
    public static IServiceCollection AddRealtimePruning(this IServiceCollection services) =>
        services.AddFoundationRealtimePruning<AppDbContext>();

    /// <summary>
    /// O trabalho do barramento (com <c>Nats:Url</c>): a outbox de mensagens e os consumidores do app. Só no worker.
    /// </summary>
    public static IServiceCollection AddBusProcessing(this IServiceCollection services, IConfiguration configuration) =>
        services.AddBusWork(configuration);

}
