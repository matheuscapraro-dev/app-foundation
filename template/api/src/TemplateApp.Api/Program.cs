using System.Reflection;
using TemplateApp.Api;
using TemplateApp.Api.Mcp;
using TemplateApp.Api.Observability;
using TemplateApp.Application;
using TemplateApp.Domain.Identity;
using TemplateApp.Infrastructure;
using TemplateApp.Infrastructure.Persistence;
using Foundation.Audit.AspNetCore;
using Foundation.Help.AspNetCore;
using Foundation.Identity.AspNetCore;
using Foundation.Labels.AspNetCore;
using Foundation.Notes.AspNetCore;
using Foundation.RecordSearch.AspNetCore;
using Foundation.Search.AspNetCore;
using Foundation.Notifications.AspNetCore;
using Foundation.Realtime.AspNetCore;
using Foundation.ServiceAuth;
using Foundation.Views.AspNetCore;
using Foundation.Web;
using Foundation.Storage.AspNetCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
var generatingOpenApi = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

if (generatingOpenApi)
{
    // O build sobe o app só para gerar o contrato OpenAPI, sem provedor de identidade: valores neutros, nada se
    // conecta a eles.
    builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Auth:Providers:microsoft:Authority"] = "https://openapi.invalid",
        ["Auth:Providers:microsoft:ClientId"] = "openapi-build",
        ["Auth:Providers:microsoft:ClientSecret"] = "openapi-build",
    });
}

builder.AddObservability();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddWebApi(builder.Configuration);

// O build sobe o app, sem banco, só para gerar o contrato OpenAPI; aí nada roda em segundo plano.
if (!generatingOpenApi)
{
    // Chaves do login externo e do cadastro em andamento, no banco (todas as instâncias leem as mesmas).
    builder.Services.AddSharedDataProtection(builder.Configuration);
    builder.Services.AddRealtimeFanOut();

    // Em produção quem entrega os eventos é o worker (Outbox:Enabled = false aqui). Em
    // desenvolvimento a API faz isso também, para funcionar sozinha com um `dotnet run`.
    builder.Services.AddOutboxProcessing();
    builder.Services.AddNotificationEmails();
}

var app = builder.Build();

// `dotnet TemplateApp.Api.dll --migrate` aplica as migrations e sai (passo de deploy).
if (args.Contains("--migrate"))
{
    await app.Services.MigrateDatabaseAsync();
    return;
}

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await app.Services.MigrateDatabaseAsync();
}

// A ordem dos middlewares é parte do desenho de segurança; vem pronta da plataforma.
app.UseFoundationWeb();

app.MapFoundationHealthChecks();

var api = app.MapGroup("/api/v1");
api.MapFoundationAuthEndpoints();
api.MapFoundationMemberEndpoints(team => team.TeamPermission = Permissions.AppUse);
// Os avisos e o stream das telas são da plataforma; aqui só a permissão de quem usa o app.
api.MapFoundationNotifications().RequirePermission(Permissions.AppUse);
api.MapFoundationStream();
// As notas da equipe (com menções e arquivos) sobre os registros do app; quem lê e escreve em cada
// registro é o app que diz (Application/Notes/AppNoteTargets).
api.MapFoundationNotes().RequirePermission(Permissions.AppUse);
// As etiquetas e as visões salvas (com as permissões dadas na Infrastructure) e a ajuda (primeiros passos
// e o que a ajuda lembra de cada pessoa).
api.MapFoundationLabels();
api.MapFoundationViews();
api.MapFoundationHelp().RequirePermission(Permissions.AppUse);
// A busca no que a equipe escreveu (as notas e o que o app registrar em Infrastructure/Search), pela paleta.
api.MapFoundationSearch().RequirePermission(Permissions.AppUse);
// O cérebro: a tela de quem configura e o cérebro em cada assunto (as permissões vêm da Infrastructure).
// A auditoria (quem mudou, quando e o quê) e a volta do que foi tirado: da plataforma, com o que é do app em AuditSetup.
api.MapFoundationAudit();
// Os registros pelo nome, na paleta: os deste app e, por app, os dos outros.
api.MapFoundationRecordSearch().RequirePermission(Permissions.AppUse);
// A mesma busca para a paleta dos outros apps, em nome da pessoa e com o papel dela aqui.
app.MapFoundationRecordSearchForApps().RequirePermission(Permissions.AppUse);

// Os links assinados do storage em disco: o navegador manda e baixa os arquivos por aqui. Com um bucket
// (S3/R2), os links apontam direto para ele e este endpoint fica sem uso. O token assinado é a autorização.
api.MapLocalBlobEndpoints("/storage/local")
    .AllowAnonymous()
    .ExcludeFromDescription();

// O app como servidor MCP (agentes e o Assistente), com token do provedor de identidade.
app.MapAppMcp();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

await app.RunAsync();
