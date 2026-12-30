# Backend compartilhado (`Foundation.*`)

O que todo serviço .NET deste repositório usa: camadas, persistência, identidade, auditoria, mensageria e observabilidade. Os apps
referenciam os projetos direto (ADR 0001).

- [Mensageria](docs/mensageria.md)
- [Modelo de segurança](docs/modelo-de-seguranca.md)
- [Decisões](docs/adr)

## Projetos

| Pacote | O que é | Quem referencia |
| --- | --- | --- |
| `Foundation.Domain` | `Result`/`Error`, `Entity`/`AggregateRoot` (UUID v7), `IDomainEvent` + `[DomainEvent]`, `ITenantOwned`, `IAuditable`, `IActorStamped`, `ISoftDeletable` (exclusão lógica), `[NotAudited]` e `[AuditMasked]` (o que fica fora da trilha de auditoria e o que é sensível), `PaletteColor` (as cores que a equipe escolhe) | Domínio do app |
| `Foundation.Application` | Behaviors do Mediator (validação pelo FluentValidation, span e log por caso de uso), `PagedResult` e paginação, `TextSearch` (busca de lista sem maiúscula nem acento, igual em memória e na consulta), `ITenantContext`, `ICurrentActor`, `IUserContext`, `IClientInfo`, `IDomainEventHandler`, `QueryFilters`, `ReportPeriod` (o período dos relatórios no fuso da empresa: padrão, validação, comparação e os pontos da série) e `ReportMath`, `TelemetryTags` (os nomes padrão de empresa, pessoa, erro e trabalho de fundo), `WorkTelemetry`/`WorkScope` (rastro, contexto nos logs, linha de resumo e a métrica `foundation.work.duration` por unidade de trabalho de fundo), `AppOptions` (seção `App`: endereço do front e nome do produto), `IEmailSender` e `EmailLayout` (a casca dos e-mails) | Aplicação do app |
| `Foundation.Persistence` | EF Core + Postgres: `PlatformDbContext` (isolamento por empresa na leitura), carimbos e barreira de escrita, exclusão lógica (`SoftDeleteInterceptor`: remover um `ISoftDeletable` marca quando e quem, o filtro `deleted` o esconde, `SoftDeleteScope.Purge` apaga de verdade e `Restore` traz de volta), outbox de eventos de domínio com entrega em segundo plano, `PostgresListener` e `NotifiedBatchProcessor` (filas acordadas por NOTIFY), gatilhos para as migrations, `DatabaseErrors`, `AddFoundationDataProtection` (chaves do Data Protection no banco, cifradas por certificado) | Infraestrutura do app |
| `Foundation.Identity.Domain` | A conta da pessoa (`User`, entrando pelo provedor de identidade), `TenantBase` (a empresa do app herda), `Role`, `Membership`, `Invitation`, `Session`, `SecurityEvent`, `SecretToken`, `AuthErrors`/`MemberErrors`. Sem banco nem framework | Domínio do app |
| `Foundation.Identity` | Casos de uso de login e cadastro pelo provedor externo, troca de empresa, sessões (`SessionManager`, validação com cache e expiração deslizante), equipe e convites; `SignInService`, `SecurityLog`, `AccessTokenIdentityResolver`; o e-mail de convite padrão; o registro de quem usa o app no provedor de identidade e a lista dos apps do ecossistema que a pessoa pode abrir (`AddFoundationAppAccessDirectory`); o modelo de EF (`AddFoundationIdentity<TTenant>`) | Aplicação do app (o contexto implementa `IIdentityDbContext`) |
| `Foundation.Identity.AspNetCore` | Cookie de sessão (esquema `Session`, `__Host-` com HTTPS), login e saída pelo provedor de identidade (OIDC com PKCE conduzido pela API, back-channel logout, aviso de conta desativada assinado), cadastro em andamento num cookie protegido, `HttpSessionUser`, permissões pelo papel e as rotas `/auth`, `/members`, `/invitations` e `/team` | API do app |
| `Foundation.Identity.Testing` | Provas de integração: provedor de identidade de mentira em memória (`FakeOidcProvider`: `id_token`, logout back-channel e access token assinados, chave errada para forjar) e o login de ponta a ponta (`SignInAsync`) | Provas de integração do app |
| `Foundation.Email` | E-mail transacional (`AddFoundationEmail`): no log em desenvolvimento, pelo Brevo em produção (`Email:Provider`), configuração conferida na partida | Infraestrutura do app (worker) |
| `Foundation.Mcp` | Entrada `/mcp` para agentes: token do provedor de identidade validado na API (emissor, audiência, assinatura, cliente aceito), empresa pelo cabeçalho `Foundation-Tenant` e papel pelo vínculo, como numa sessão; esquema que escolhe pela rota; servidor MCP sem estado e metadados do recurso (RFC 9728); chamada com `Idempotency-Key` roda uma vez só (24 h, no `IDistributedCache` do app ou na memória). As ferramentas são do app | API do app |
| `Foundation.ServiceAuth` | Um app chamando outro em nome de uma pessoa: o token de máquina do app que chama (client_credentials no provedor de identidade, `IServiceTokenSource`), a pessoa (`Foundation-Actor`, o `sub`) e a empresa (`Foundation-Organization`) nos cabeçalhos. Quem recebe valida o token (audiência, assinatura, app conhecido em `ServiceAuth:Callers`) e age como a pessoa em `/api/svc`, com o papel do vínculo (`IServiceCaller` diz que app chamou). `AddFoundationServiceClient` dá o `HttpClient` que já sai assim, e `MapFoundationServiceProxy` deixa a tela de um app usar as rotas de outro pelo próprio servidor, com o mesmo login. Seção `ServiceAuth` | API do app |
| `Foundation.Observability` | OpenTelemetry igual em todo processo: logs (JSON fora do desenvolvimento), traces e métricas com serviço, versão e ambiente, todas as fontes `Foundation.*` já ligadas, HTTP de saída, runtime, Postgres e exportação OTLP pelas variáveis `OTEL_*`; os logs por chamada HTTP de saída e por tentativa do Polly ficam só a partir de aviso | Infraestrutura do app (API e worker) |
| `Foundation.Web` | ASP.NET Core: `Result` em ProblemDetails com `code` e `traceId` (`ApiResults`), tratamento de exceções extensível (`IExceptionProblemMapper`), cabeçalhos de segurança, CSRF e CORS pela mesma lista de origens, limites de requisição, escopo da empresa por requisição (`TenantAgnostic`), `RequirePermission` (`IPermissionEvaluator`), rotas de saúde, OpenAPI e telemetria das requisições (`WithFoundationWebTelemetry`) | API do app |
| `Foundation.References` | Registros que outros apps citam: o app descreve cada tipo (`ReferenceDescriptor<T>`: título, subtítulo, situação, caminho), e o `ReferenceOutboxInterceptor` grava `foundation.refs.entity.changed/deleted` na outbox da mensageria, na mesma transação, com a organização da empresa (`ITenantOrganizations`) no envelope. Liga com `References:Enabled` | API e worker do app |
| `Foundation.Audit` | A trilha de auditoria de todo app (ver o [ADR 0012](docs/adr/0012-auditoria-de-mudancas.md)): o `AuditInterceptor`, por último no `DbContext`, grava em `audit_entries` uma linha por registro criado, alterado, excluído ou restaurado, com campo, antes e depois, na mesma transação e sem o caso de uso chamar nada. Toda entidade do modelo entra; fica de fora o que tem `[NotAudited]` ou `options.Ignore<T>()`. O app dá o nome estável (`Entity<T>().Name("deal")`) e a raiz (`PartOf<Deal>(x => x.DealId)`); campo sensível (`[AuditMasked]` ou pelo nome) registra que mudou, sem o valor; exclusão guarda o retrato. `AuditScope` troca o autor (`ActAs`: agente, automação, carga) e o volume (`Summary`, `Off`); `AuditTrail.Record` grava ações que não mudam dado e gravações por fora do contexto; `AuditReader` lê por registro ou pela empresa. `AuditAnonymizer` atende ao pedido de apagamento de uma pessoa (tira os valores, mantém quem e quando); `AddFoundationAuditMaintenance()`, no worker, mede a trilha para o painel e, com `Audit:Maintenance:RetentionDays`, tira o que venceu. Tabela com `modelBuilder.AddFoundationAudit()`; liga e desliga com `Audit:Enabled` | API e worker do app |
| `Foundation.Audit.AspNetCore` | `MapFoundationAudit()`: `GET /audit/trail` (a trilha em fatias, por cursor e sem total: a que a tela usa), `GET /audit/summary` (contagem por tipo e por pessoa, para as abas e os filtros) e `GET /audit`, a trilha de um registro (com o que pertence a ele) ou da empresa, com filtros por pessoa, campo, operação e período, sob `Audit.ReadPermission` e a regra de leitura do registro que o app der (`IAuditAccess`); `.WithFoundationAudit()` soma ao `/mcp` as ferramentas `audit_summary` e `audit_trail_list`, com as mesmas regras | API do app |
| `Foundation.Realtime` | O stream das telas abertas: `IRealtimePublisher` grava uma dica curta (ids) na transação do app, numerada por empresa sem buracos (`stream_events` e `stream_cursors`, no modelo com `AddFoundationRealtime<TTenant>()`), para todos com uma permissão, para uma pessoa ou de fora de uma requisição (`PublishInTenantAsync`). O NOTIFY acorda todas as instâncias (`AddFoundationRealtimeFanOut`), o worker apaga o que passou do prazo (`AddFoundationRealtimePruning`) e a posição vai para o `/auth/me` (`IRealtimeCursor`). `IRecordPresence` diz quem está com cada registro aberto agora: vive na memória das instâncias, que se avisam pelo mesmo canal, sem tabela nem histórico. Seção `Realtime` | API e worker do app |
| `Foundation.Realtime.AspNetCore` | `MapFoundationStream()`: o endpoint SSE, com retomada por `Last-Event-ID` ou `?since=`, `hello` e `ping`, filtro por pessoa e pelo `IPermissionEvaluator` do app e limite de abas por pessoa (`AddFoundationStreamEndpoint`). `MapFoundationPresence()`: a tela aberta dá sinal (`PUT /presence/{tipo}/{id}`) e recebe quem mais está no registro | API do app |
| `Foundation.Notifications` | Avisos para a equipe (ver o [ADR 0003](docs/adr/0003-avisos-da-plataforma.md)). O app registra os tipos (`AddNotificationKind`: tópico, prioridade, canais padrão, espera do e-mail) e escreve o texto e o caminho (`INotificationRenderer`); o `INotifier` decide quem recebe (nunca quem fez, só membros ativos) e soma os motivos sobre o mesmo alvo (`app/tipo/id`) num aviso só, do tipo mais forte. Inclui a central da pessoa (`NotificationCenter`), as preferências por tópico e canal, o aviso na hora pelo stream e o e-mail em lote dos não lidos no worker (`AddFoundationNotificationEmails`). Tabelas com `modelBuilder.AddFoundationNotifications<TTenant>()` | API e worker do app |
| `Foundation.Notifications.AspNetCore` | `MapFoundationNotifications()`: lista em páginas, resumo para o sino, ler, não lido, arquivar, ler todos de um tópico ou alvo, vistos e preferências. No `/mcp` do app, `.WithFoundationNotifications()` soma `notifications_summary` (os avisos sem ler de quem pede) | API do app |
| `Foundation.Files` | Arquivos enviados pela tela (ver o [ADR 0004](docs/adr/0004-arquivos-e-notas.md)): o registro de cada um (`StoredFile`: uso, tipo conferido pelos bytes, tamanho, hash), as regras por uso (`FilePolicy`, `FileTypes`), a cota da empresa, o envio direto ao storage com link assinado e a confirmação (`FileUploads`), a chave no storage (`IFileKeyLayout`), a saída dos bytes quando o registro sai e a limpeza no worker do que ficou abandonado ou sem uso (`AddFoundationFileJanitor`, `IStoredFileUsage`). Tabela com `modelBuilder.AddFoundationFiles<TTenant>()`; seção `Files` | API e worker do app |
| `Foundation.Notes` | Notas da equipe sobre qualquer registro do app (alvo `app/tipo/id`): menções `<@id>` que viram aviso (tipo `note.mention`, com o texto escrito pelo pacote) e recibo para quem escreveu, fixar no topo, corrigir e apagar só por quem escreveu e arquivos anexados. O app diz quem lê e escreve em cada alvo e como ele se chama (`INoteTargets`). Tabelas com `modelBuilder.AddFoundationNotes<TTenant>()` | API e worker do app |
| `Foundation.Notes.AspNetCore` | `MapFoundationNotes()`: lista de um alvo, escrever, corrigir, apagar, fixar, ler as menções, quem pode ser marcado, enviar e baixar os arquivos | API do app |
| `Foundation.Labels` | Etiquetas da empresa (ver o [ADR 0005](docs/adr/0005-etiquetas-visoes-e-ajuda.md)): soltas ou em grupos com regra (escopos do app onde valem, uma ou várias, obrigatória), o catálogo com o uso de cada uma (`LabelCatalog`), as regras da escolha (`LabelRules`) e a marcação de registros por escopo (`ItemLabels`; quem guarda em tabela própria conta o uso por `ILabelUsage`). Tabelas com `modelBuilder.AddFoundationLabels<TTenant>()`; evento `labels.changed` nas telas | API e worker do app |
| `Foundation.Labels.AspNetCore` | `MapFoundationLabels()`: `/labels` e `/label-groups`, com as permissões de `LabelsOptions` | API do app |
| `Foundation.Assignment` | Responsável padrão (ver o [ADR 0010](docs/adr/0010-responsavel-padrao.md)): regra de quem recebe por porta de entrada do app, com recorte opcional (`IAssignmentScopeSource`); `AssignmentRouter` escolhe a pessoa ao criar o registro (só membro ativo com a permissão da porta) e confere quem pode receber no repassar e no pegar; `AssignmentNotices` dá os avisos da troca (quem recebe, quem perdeu); regras de quem sai da empresa caem. Tabela com `modelBuilder.AddFoundationAssignment<TTenant>()` | API e worker do app |
| `Foundation.Assignment.AspNetCore` | `MapFoundationAssignment()`: `/assignment-rules`, com as permissões de `AssignmentOptions` | API do app |
| `Foundation.Views` | Visões salvas de uma lista do app (os parâmetros do endereço da tela, com nome), pessoais ou da equipe (`SavedViewBook`). Tabela com `modelBuilder.AddFoundationViews<TTenant>()` | API do app |
| `Foundation.Views.AspNetCore` | `MapFoundationViews()`: `/saved-views`, com a permissão das visões da equipe | API do app |
| `Foundation.Help` | O estado da ajuda de cada pessoa (cartão de primeiros passos, novidades vistas) e os primeiros passos do app (`ISetupStep`, prontos pelos dados) (`HelpBook`). Tabela com `modelBuilder.AddFoundationHelp<TTenant>()` | API do app |
| `Foundation.Help.AspNetCore` | `MapFoundationHelp()`: `/help/setup` e `/help/state` | API do app |
| `Foundation.Search` | Busca no que a empresa escreveu (ver o [ADR 0006](docs/adr/0006-busca.md)): o app registra uma fonte por tipo de conteúdo (`ISearchSource`: tipo, permissão, o documento com título, texto, caminho e ligações `app/tipo/id`, e uma regra extra para esconder) e chama `SearchIndex.RefreshAsync` quando um registro muda (`RefreshLinkedAsync` quando o registro de cima muda). A consulta (`ContentSearch`) junta palavras (sem acento, pelo radical) e significado (pgvector e embeddings, seção `Search:Embeddings`) e filtra por empresa e permissão antes de ordenar. A manutenção no worker (`AddFoundationSearchMaintenance`, seção `Search:Maintenance`) indexa o que já existia, calcula os vetores e limpa o que sumiu. Tabela com `modelBuilder.AddFoundationSearch<TTenant>()` | API e worker do app |
| `Foundation.Search.AspNetCore` | `MapFoundationSearch()`: `GET /search?q=&limit=&kind=` | API do app |
| `Foundation.Messaging.Actors` | A autoria do que chega pelo barramento: o que um consumidor grava sai na auditoria com o nome do app que publicou a mensagem. Vem junto com a equipe compartilhada e com a caixa de avisos (`AddFoundationBusActors()`) | Worker do app (sem referenciar) |
| `Foundation.RecordSearch` | A busca de registros (o pedido, o cliente) pelo código ou pelo nome (ver o [ADR 0013](docs/adr/0013-busca-de-registros-entre-apps.md)): o app descreve cada tipo uma vez (`IRecordSource`, `AddRecordSource<T>()`), com a permissão da tela, e a mesma fonte serve à paleta dele e à dos outros apps (`RecordFinder`). Sem tabela | API do app |
| `Foundation.RecordSearch.AspNetCore` | `MapFoundationRecordSearch()`: `GET /records/search` (este app) e `GET /records/search/{app}` (outro app, em nome de quem está logado; fora do ar ou sem acesso volta `available: false`); `MapFoundationRecordSearchForApps()`: a rota de serviço que responde aos outros; `AddFoundationRecordSearchAcrossApps(configuration)`: os clientes de todos os apps de `ServiceAuth:Services` | API do app |
| `Foundation.Storage.Abstractions` | Contratos do storage de arquivos (`IBlobStore`, `IBlobUrlSigner`, `BlobKey`) | Aplicação do app |
| `Foundation.Storage` | Containers nomeados, disco local, memória, telemetria, health check, registro no DI | Infraestrutura do app |
| `Foundation.Storage.S3` | Provedor S3 (R2, MinIO, AWS) com os ajustes do R2 | Infraestrutura do app |
| `Foundation.Storage.AspNetCore` | Endpoint dos links assinados do disco local (desenvolvimento e provas) | API do app |

## Persistência no app

```csharp
// Contexto: herda da base, aplica as configurações dele e chama a base por último.
internal sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant)
    : PlatformDbContext(options, tenant)
{
    protected override Type? TenantEntityType => typeof(Tenant); // chave estrangeira das entidades da empresa

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        modelBuilder.AddDomainEventOutbox();
        base.OnModelCreating(modelBuilder);
    }
}

// Registro: o app dá o ICurrentActor (quem age) e a ordem dos interceptores.
services.AddFoundationPersistence(listener => listener.ApplicationName = "meuapp");
services.AddDomainEventOutbox(typeof(MinhaEntidade).Assembly);
services.AddDbContext<AppDbContext>((provider, options) => options
    .UseFoundationNpgsql(connectionString)
    .AddInterceptors(
        provider.GetRequiredService<EntityStampingInterceptor>(),
        provider.GetRequiredService<DomainEventOutboxInterceptor>()));

// No processo que entrega os eventos (worker; ou a API sozinha em desenvolvimento):
services.AddDomainEventProcessing<AppDbContext>(outbox => outbox.NotificationChannel = "meuapp_outbox");
```

Chaves do Data Protection (tokens, senhas e cookies que o app protege): `services.AddFoundationDataProtection<AppDbContext>(configuration, "MeuApp")`, com o `AppDbContext` implementando `IDataProtectionKeyContext`. Elas ficam no banco, cifradas pelo certificado de `DataProtection:Certificate` (PKCS#12 sem senha, em base64, entregue pela configuração do servidor). Quem lê só o banco não as abre. Chaves gravadas antes do certificado são cifradas na partida; para trocar o certificado, o antigo vai em `DataProtection:PreviousCertificates`. Sem certificado fora de desenvolvimento, a partida avisa no log.

Na migration que cria a outbox, `migrationBuilder.CreateInsertNotifyTrigger("outbox_messages", "meuapp_outbox", "notify_outbox_message")` liga o aviso que acorda a entrega na hora. A mesma peça serve para qualquer fila do app guardada no banco: herde de `NotifiedBatchProcessor`.

## Telemetria no app

```csharp
// Em todo processo: o nome do serviço e as fontes próprias do app (valem para trace e métrica).
builder.AddFoundationTelemetry("meuapp-worker", MeuAppTelemetry.Name);

// Na API, encadeie as requisições; a saúde já fica fora dos traces, e o app tira as rotas longas.
builder.AddFoundationTelemetry("meuapp-api", MeuAppTelemetry.Name)
    .WithFoundationWebTelemetry("/api/v1/stream");
```

Sem `OTEL_EXPORTER_OTLP_ENDPOINT` nada é exportado. O ambiente (`deployment.environment.name`) vem de `Telemetry:Environment` (acc, prod), porque o do .NET é "Production" em todo servidor. Fonte nova de pacote da plataforma começa com `Foundation.` e entra sozinha. Instrumentação a mais encadeia no retorno (`.WithTracing(...)`, `.WithMetrics(...)`).

## Identidade no app

```csharp
// Domínio: a empresa do app herda a da plataforma e acrescenta o que é só dela.
public sealed class Empresa : TenantBase { /* campos do app */ }

// Contexto: implementa IIdentityDbContext e põe as tabelas no modelo.
IQueryable<TenantBase> IIdentityDbContext.Tenants => Empresas;
modelBuilder.AddFoundationIdentity<Empresa>();

// Registro: o app diz as permissões de cada papel, como nasce uma empresa e como sai o convite.
services.AddFoundationIdentity();
services.AddSingleton<IRolePermissions, PermissoesPorPapel>();
services.AddScoped<ITenantProvisioner, NovaEmpresa>();
services.AddScoped<IInvitationMailer, EmailDeConvite>();
services.AddScoped<ISessionUser, UsuarioDaRequisicao>(); // a camada web lê da sessão
services.AddMediator(o => o.Assemblies = [typeof(Program), typeof(IdentityDependencyInjection)]);
services.AddDomainEventOutbox(typeof(MinhaEntidade).Assembly, typeof(User).Assembly);
```

Na API, o cookie, o login pelo provedor de identidade e as rotas:

```csharp
services.AddAuthentication(SessionAuthenticationDefaults.Scheme)
    .AddFoundationIdentityWeb(builder.Configuration); // Auth:Providers:foundation (Authority, ClientId, ClientSecret)
var api = app.MapGroup("/api/v1");                  // IdentityWebOptions.ApiPrefix
api.MapFoundationIdentityEndpoints(o => o.TeamPermission = "orders:read");
```

Para agentes (MCP), o esquema padrão passa a escolher pela rota e as ferramentas são do app:

```csharp
services.AddAuthentication(McpAuthenticationDefaults.RouteScheme)
    .AddFoundationIdentityWeb(builder.Configuration)
    .AddFoundationMcpAuthentication(builder.Configuration); // Mcp:Enabled, Mcp:Audiences, Mcp:AllowedClients
services.AddFoundationMcp("meuapp", "Meu App", "O que o agente encontra aqui.").WithTools<MinhasFerramentas>(McpServer.JsonOptions);
app.MapFoundationMcp();
```

Entre apps (um app usa as rotas de outro em nome de quem está logado), o esquema padrão passa a
escolher também `/api/svc`, e quem chama registra o app chamado e, se a tela dele mostra o outro, o repasse:

```csharp
services.AddAuthentication(ServiceAuthDefaults.RouteScheme)
    .AddFoundationIdentityWeb(builder.Configuration)
    .AddFoundationMcpAuthentication(builder.Configuration)
    // ServiceAuth:Audiences e ServiceAuth:Callers (svc-sample → sample): quem pode chamar este app.
    .AddFoundationServiceAuthentication(builder.Configuration, otherwise: McpAuthenticationDefaults.RouteScheme);

// Quem chama: ServiceAuth:Client (a conta svc-<app>) e ServiceAuth:Services:tasks:BaseUrl.
services.AddFoundationServiceClient(builder.Configuration, "tasks");
api.MapFoundationServiceProxy("/tasks", "tasks"); // /api/v1/tasks/x → /api/svc/v1/x do tasks
```

O front fica em `App:BaseUrl` e tem as telas padrão `/login`, `/invite`, `/no-access` e `/signup/finish`. As permissões de equipe exigem `IdentityPermissions.ManageMembers` (`users:manage`), que o app põe no mapa dos papéis.

Configuração em `Auth` (`AllowSelfSignup`, `BootstrapOwners`, `CentralProvider`, `Session`). Os papéis são da plataforma (dono, administrador, gestor, atendente) e gravados como texto; as permissões de cada um, do app. `IRealtimeCursor` (a posição do stream no "quem sou eu") e `IAppAccessDirectory` (o acesso no provedor de identidade) são opcionais. `GET /auth/apps` devolve os apps do ecossistema que a pessoa logada pode abrir, com este marcado, para o menu de troca de app da casca: `IEcosystemApps` lê a lista que o provedor de identidade publica (`Auth:Providers:{provedor}:AppsPath`, padrão `portal/apps.json`) e os papéis da pessoa no projeto do ecossistema, faz as duas leituras ao mesmo tempo e as guarda em memória (10 e 5 minutos). Se o provedor de identidade falhar, vale a última leitura que deu certo (por até 6 horas, perguntando de novo a cada minuto) e, sem nenhuma, a lista vem vazia. Quem chama `AddFoundationAppAccessDirectory` já tem isso, sem configuração nova.

## API no app

```csharp
// Registro: o app dá a autenticação, quem está logado (IUserContext) e quem decide as permissões.
builder.Services.AddFoundationWeb();
builder.Services.AddFoundationOpenApi("Minha API", "Autenticação por cookie de sessão.");
builder.Services.AddAuthentication(/* esquema do app */);
builder.Services.AddScoped<IUserContext, UsuarioDaRequisicao>();
builder.Services.AddSingleton<IPermissionEvaluator, PermissoesPorPapel>();

var app = builder.Build();
app.UseFoundationWeb();           // a ordem dos middlewares é parte da segurança
app.MapFoundationHealthChecks();  // /health/live, /health/ready e /health/dependencies (HealthCheckTags)

app.MapGet("/pedidos/{id}", async (Guid id, ISender sender) => (await sender.Send(new BuscarPedido(id))).ToOk())
    .RequirePermission("pedidos.ler");
app.MapPost("/conta/convites/{token}", ...).TenantAgnostic(); // trata da conta, não de dados da empresa
```

Configuração: `Security` (origens do front, proxies confiáveis), `RateLimiting` (por pessoa ou IP, `GlobalPermitsPerMinute`; por empresa, somando todas as pessoas dela, `TenantPermitsPerMinute`; e o de login, `RateLimitPolicies.Auth`) e `DatabaseQueries` (consultas ao banco por requisição: métrica `foundation.http.server.db_queries` por rota, tag `db.query_count` no trace, aviso no log acima de `WarnAbove` (padrão 30, o sinal do N+1) e o cabeçalho `Server-Timing` com `ServerTiming=true`, para o DevTools e as provas do app; a contagem vem de `DatabaseQueries`, que todo contexto herdado de `PlatformDbContext` alimenta e que um job pode abrir com `DatabaseQueries.Begin()`). Políticas próprias do app usam as chaves de `RateLimitPartitions`; exceções que o app conhece viram resposta por um `IExceptionProblemMapper` registrado por ele. Sem `IPermissionEvaluator`, nenhuma permissão é concedida.

## Comandos

- `dotnet build` nesta pasta: avisos são erros.
- `scripts/check.sh backend` na raiz: build e todas as provas, com os serviços de que elas precisam.
