# Arquitetura e convenções

O que não é do assunto do app vem da base (`backend/` e `frontend/packages/`, por referência direta no monorepo), e
aqui fica só o que ele sabe fazer. Melhoria no que é comum (login, equipe, a casca do front, os workflows) é feita na
base e vale para todos os apps no mesmo PR; nunca copie código dela para cá.

| Peça | Onde mora |
| --- | --- |
| Backend comum (`Result`, camadas, persistência, web, identidade, auditoria, mensageria, MCP, telemetria) | `backend/src/Foundation.*` |
| Contratos de eventos | `backend/src/Foundation.Contracts`, com `backend/catalog.json` |
| Interface (componentes, tokens, casca, kit de provas) | `frontend/packages/*` |
| Forma de um app novo | `template/`, gerado por `scripts/new-app.mjs` |

## Backend (`api`)

### Camadas e processos

```
TemplateApp.Domain          Entidades, regras e eventos. Não depende de nada.
TemplateApp.Application     Casos de uso (um arquivo por caso), validação, portas.
TemplateApp.Infrastructure  Banco (EF Core + Postgres), outbox, e-mail, telemetria.
TemplateApp.Api             Processo HTTP: endpoints, autenticação, segurança, MCP.
TemplateApp.Worker          Processo de segundo plano: entrega da outbox.
```

A dependência só aponta para dentro (Api/Worker → Infrastructure → Application → Domain), e os dois
processos não se conhecem. `TemplateApp.ArchitectureTests` quebra o build se alguém violar isso. Em
desenvolvimento a API também entrega a outbox (`Outbox:Enabled = true`), para funcionar sozinha com um
`dotnet run`; em produção isso é papel do worker. Reflexão sobre "os tipos do domínio" usa um tipo do app
como âncora (`typeof(Tenant).Assembly`), nunca `Entity` ou `IDomainEvent`, que moram em outro assembly.

### Anatomia de um caso de uso

Cada caso de uso é um arquivo em `Application/<Módulo>/` com três partes: o **Command ou Query** (os dados
de entrada), o **Validator** (FluentValidation: falha vira HTTP 400 com erros por campo, sem chegar ao
handler) e o **Handler**, que devolve `Result<T>`: o valor ou um `Error` com código estável. O endpoint só
traduz HTTP para o caso de uso e de volta:

```
endpoint → instrumentação (span + log) → validação → handler → Result → resposta HTTP
```

A regra mora no domínio, uma vez: o agregado decide o que pode (um método que devolve `Result`). Comandos
que alteram um agregado seguem uma receita só (carregar, aplicar, gravar, responder), num serviço do
módulo; a resposta de um módulo é projetada num lugar só.

### Isolamento entre empresas

Toda entidade `ITenantOwned` recebe um filtro automático por empresa (sem empresa no contexto, a consulta
não devolve nada), e um interceptor preenche a empresa de registros novos e recusa gravar dado de outra.
Ignorar o filtro exige `IgnoreQueryFilters([QueryFilters.Tenant])`, com um comentário dizendo por quê. A
conta é da pessoa, não da empresa: `User`, `Session` e `SecurityEvent` não são `ITenantOwned`;
`Membership` e `Invitation` são.

### Eventos e outbox

Um agregado levanta um evento; no `SaveChanges` ele vai para `outbox_messages` na mesma transação, e o
worker chama os `IDomainEventHandler<T>`. Entrega pelo menos uma vez (handlers idempotentes), sem espera
(um gatilho faz `NOTIFY` e o processador acorda na hora), em várias instâncias sem duplicar. Todo evento
tem um nome público estável (`[DomainEvent("assunto.acontecimento")]`). Quem reage aos eventos de um
módulo fica em `<Módulo>EventHandlers.cs`, uma classe por responsabilidade.

### Barramento

O barramento (NATS JetStream) liga quando há `Nats:Url`; sem ele, nada do barramento sobe e o app funciona
sozinho. Tudo mora em `Infrastructure/Bus/BusSetup.cs`: a conexão, a saúde (`/health/dependencies`), a
mensageria e, no worker (`AddBusProcessing`), os streams, o despachante da outbox de mensagens
(`messaging_outbox`, gravada na mesma transação) e os consumidores duráveis.

Evento novo para outros serviços: o contrato em `Foundation.Contracts`, o app e o consumidor em
`backend/catalog.json` (os testes reescrevem as permissões do NATS) e o registro em `BusSetup`. O caminho
inteiro, com nomes, versões, retentativas e a fila de falhas, está em `backend/docs/mensageria.md`.

### Tempo real

As telas abertas recebem dicas pelo stream da plataforma (`Foundation.Realtime`, `GET
/api/v1/stream`, SSE com retomada). Quem publica é um handler de evento de domínio que chama
`IRealtimePublisher.PublishAsync("<coisa>.changed", payload, permissão)`: a dica vai na transação do
handler, numerada por empresa, e o `NOTIFY` acorda as instâncias da API. **Evento do stream é dica, não
dado**: só ids, nada sensível; a tela relê pelo cache. Nome novo entra numa constante da Application **e**
em `web/src/features/stream/contract.ts`, com o esquema zod do payload. Seção `Realtime` (o worker
apaga o que passou de `Retention`).

### Avisos

O sino, a central (`/notifications`), as preferências e o e-mail dos não lidos são da plataforma
(`Foundation.Notifications`, ADR 0003 em `backend/docs/adr`). O app só:

- registra os tipos em `Application/Notifications/AppNotifications.cs` (`AppNotificationKinds.All`: nome
  estável, tópico, prioridade, canais padrão);
- escreve o texto e o caminho de cada um em `AppNotificationRenderer` (em lote, pelo alvo
  `templateapp/<tipo>/<id>` de `AppTargets`);
- avisa num handler de evento de domínio: `INotifier.NotifyAsync(new NotificationRequest(kind, target,
  recipients, actorId))` e `SaveChangesAsync`. A plataforma não avisa quem fez, só membros ativos, e soma
  os motivos sobre o mesmo alvo num aviso só. Ao abrir o registro, a tela lê os avisos dele
  (`POST /api/v1/notifications/read` com o `target`); apagar o registro pede `INotifier.RemoveForTargetAsync`.

No front, o tópico novo entra em `features/notifications/topics.ts` (o texto do filtro e das
preferências); o cartão "Avisos" das configurações só aparece com algum tópico. O e-mail dos não lidos
sai pelo worker (`Notifications:Email`).

### Arquivos e notas

As notas da equipe sobre um registro (texto com `@` para marcar alguém, arquivos, fixar no topo) e os
arquivos enviados pela tela são da plataforma (`Foundation.Notes` e `Foundation.Files`, ADR
0004 em `backend/docs/adr`). A menção vira o aviso `note.mention` (tópico `mention`), com o texto escrito
pela plataforma e recibo para quem escreveu. Para um registro ter notas:

- em `Application/Notes/AppNoteTargets.cs`, o tipo dele nos dois `switch`: quem pode ler e escrever nas
  notas do registro (`NoteAccess`: `None` se não existe ou a pessoa não vê, `Read`, `Write`) e, em lote,
  o nome e o caminho dele para o aviso ("a tarefa Trocar o piso", `/tasks/123`);
- na tela do registro, `<NotesPanel target={`templateapp/<tipo>/${id}`} focusNoteId={search.note} />`
  (`@foundation/app-shell/notes/notes-panel`), com `note` na busca da rota: o aviso leva a
  `<caminho>?note=<id>`, e a página rola até a nota;
- apagar o registro pede apagar as notas dele (e os arquivos vão junto).

Os bytes vão do navegador direto ao storage, por link assinado, e só ficam disponíveis depois de
conferidos pelos bytes. O storage é o container `files` (`Storage:Containers:files`): uma pasta em
desenvolvimento (`api/.local/storage`) e o volume do app no servidor (`Storage__Containers__files__Local__RootPath`,
da plataforma); com um bucket, `Provider: S3` e a seção `S3`. A cota por empresa é `Files:QuotaBytes`, e o
worker limpa o que foi enviado e nunca salvo. Um módulo com arquivos próprios (não de nota) usa o
`FileUploads` com um `FilePolicy` dele, registrado com `AddFilePolicy`, e diz quem usa os arquivos
(`AddStoredFileUsage`).

### Etiquetas, visões salvas e ajuda

As etiquetas, as visões salvas e a ajuda dentro do app são da plataforma (`Foundation.Labels`,
`Views` e `Help`, ADR 0005 em `backend/docs/adr`), com as telas na casca. O app novo já tem as etiquetas
soltas, a tela de etiquetas (`/settings/labels`), os primeiros passos (`/settings/setup` e o cartão do
início), a paleta (`Ctrl K`) e o botão `?`. Quem cuida dos grupos e das visões da equipe é quem tem
`settings:manage`.

- **Etiquetas numa lista**: o escopo em `Application/Organize/AppLists.cs` (`new("task", "Tarefas")`). Para
  guardar as etiquetas de cada registro, use o `ItemLabels` da plataforma (`SetAsync` confere a escolha e
  devolve o que entrou e saiu, para o histórico; `Tagged` filtra a lista; `ClearAsync` quando o registro
  sai). A rota de pôr etiquetas é do módulo, que sabe quem pode mexer no registro. Na tela, o
  `LabelsEditor` (`scope="task"`) escolhe, e `labelsOf` + `LabelPills` mostram. Um grupo obrigatório se
  cobra no módulo, no momento que ele escolher (`LabelRules.CheckRequiredAsync`). O stream relê o catálogo;
  a lista do módulo se relê no terceiro argumento de `reactToAppLabelEvents`.
- **Visões salvas numa lista**: a lista em `AppLists.ViewBoards` (`"tasks"`) e, na barra dela, o
  `SavedViewsMenu` (`board="tasks"`, a busca de agora em `currentQuery`, `onApply` troca a busca da rota).
- **Primeiros passos**: passo novo é uma classe em `Application/Help/AppSetupSteps.cs` (pronto pelos dados,
  nunca por um clique na ajuda), registrada com `AddSetupStep` na ordem em que aparece.
- **Ajuda**: o texto está em `help/` (Markdown; formato em `help/README.md`), compilado no build. Tela nova
  ganha o artigo dela em `help/screens/`, e a prova `web/vite/help-content.test.ts` falha sem ele. Um
  passeio aponta para elementos marcados com `data-help`; o ⓘ de um termo é o `TermTip` da casca.
- **Paleta**: ação global nova (criar um registro do módulo) entra numa seção em
  `features/palette/sections.ts`, que só é baixada quando a paleta abre.

### Busca

A busca no que a equipe escreveu é da plataforma (`Foundation.Search`): por palavras (sem acento, pelo radical) e, com pgvector no Postgres e uma chave em `Search:Embeddings:ApiKey` (qualquer API no formato da OpenAI), também por significado. A tela usa a seção `contentSearchSection` da paleta (`Ctrl K`), que chama `GET /api/v1/search`.

- **Cada tipo de conteúdo é uma fonte** em `Infrastructure/Search` (`ISearchSource`): o tipo (`note`), a permissão, como ler um registro (título, texto, quando, caminho na tela e as referências `app/tipo/id` ligadas) e a lista de ids. As notas já vêm (`NoteSearchSource`, que usa o nome e o caminho do `AppNoteTargets` e esconde as notas de registros que a pessoa não vê).
- **O índice é refeito pelos eventos**: o handler do tipo chama `SearchIndex.RefreshAsync(tipo, id)` quando o registro nasce, muda ou some (como o `NoteSearchIndexing`). Registro que muda de nome chama `RefreshLinkedAsync("app/tipo/id")`, e os trechos ligados a ele são refeitos.
- **O worker cuida do resto** (`Search:Maintenance:Enabled`): indexa o que existia antes, calcula os vetores que faltam e tira os trechos de registros que sumiram sem evento.
- Tipo novo na tela: um nome e um ícone em `features/palette/sections.ts` (`kinds`).

Achar um registro pelo código ou pelo nome é outra peça da plataforma (`Foundation.RecordSearch`, ADR 0013): cada tipo é um `IRecordSource` em `Application/Records`, que usa a mesma consulta da tela e diz a permissão dela, registrado com `AddRecordSource`. A mesma fonte responde à paleta daqui (`/api/v1/records/search`) e à dos outros apps (`/api/svc/v1/records/search`, em nome da pessoa). Na tela, só o ícone do tipo em `features/palette/sections.ts`.

### Auditoria de mudanças

Quem mudou, quando e o quê vem do pacote `Foundation.Audit` (ADR 0012 em `backend/docs/adr`): o `AuditInterceptor`, o último do `AppDbContext`, grava em `audit_entries` uma linha por registro criado, alterado ou excluído, com campo, antes e depois, na mesma transação da mudança.

- **Tudo entra sem pedir.** Entidade nova já é auditada. O que é do app fica em `Persistence/AuditSetup.cs`: o nome estável (`AuditNames`), o rótulo que a pessoa reconhece (`Label`), o que é parte de outro registro (`PartOf`) e o que fica de fora (`Ignore`), com o motivo.
- **O que é tirado volta.** A entidade `ISoftDeletable` fica marcada em vez de sair do banco; um `AddAuditRestore<T>` com o caso de uso de restaurar põe o botão na linha da exclusão. As notas já têm.
- **Quem fez.** A pessoa, um agente ou outro app vêm da requisição; o evento da outbox leva a causa junto. A passada automática do worker se apresenta pelo nome, depois de escolher a empresa: `ActorScope.Assume(ActorStamp.Routine("Cobrança dos atrasados"))`.
- **Gravação por fora do contexto** (`ExecuteUpdate`, `ExecuteDelete`, SQL cru) não passa pela auditoria: o arquivo diz, num comentário `// Auditoria:`, por que aquilo não é mudança de ninguém, ou registra com `AuditTrail.Record`. Há prova de arquitetura para isso.
- **Leitura:** `GET /api/v1/audit/trail` e `/audit/summary`, com a permissão `audit:read` (gestor, administrador e dono); os agentes usam `audit_summary` e `audit_trail_list`. Na tela, `/settings/audit` mostra tudo, e o `RecordAudit` (`features/audit`) é o botão discreto de um registro. As palavras ficam em `features/audit/dictionary.ts`.
- **Guarda:** para sempre. O worker só mede a trilha para o painel Auditoria do Grafana.

### Carga e limites

Toda requisição conta as consultas ao banco: acima de `DatabaseQueries:WarnAbove` (30) vira aviso no log
com a rota, e a métrica `foundation.http.server.db_queries` mostra a média por rota no Grafana. Em
desenvolvimento e nas provas, o cabeçalho `Server-Timing` traz o número (aparece no DevTools). A API
limita requisições por pessoa (`RateLimiting:GlobalPermitsPerMinute`, 300) e pela empresa inteira
(`TenantPermitsPerMinute`, 1200).

### Erros

Toda falha sai como ProblemDetails (RFC 9457) com `code` (estável, para o front decidir) e `traceId`
(liga a resposta ao log e ao trace); `detail` vem em português, pronto para mostrar à pessoa.

### Observabilidade

A mesma telemetria na API e no worker (`Foundation.Observability`): traces por requisição, caso
de uso, consulta e evento da outbox; logs estruturados (JSON em produção); métricas de runtime, HTTP,
banco e as de negócio em `ApplicationTelemetry.cs`. Saúde em `/health/live` e `/health/ready`.

### Agentes (MCP)

`/mcp` atende agentes com o token do provedor de identidade (nunca o cookie), na empresa e no papel da pessoa.
Ferramenta nova é um método em `Api/Mcp/AppTools.cs` que exige a permissão e chama o caso de uso pelo
`ISender`, com saída enxuta (`team_list` é o exemplo). Fica desligado até `Mcp:Enabled`.

## Front (`web`)

### Estrutura

```
web/src/
  app/          A composição: roteador, cache, casca da área logada e as rotas. Único lugar que
                importa de features/.
  features/     Um diretório por assunto (session, navigation, members, preferences, app-update).
  components/   Peças do app usadas por mais de uma feature (logo, botão-link).
  lib/          Utilidades sem estado de negócio (formatação, chaves de cache) e a marca (brand.ts).
  test/         A rede de mentira (MSW) e o renderApp.
web/vite/  O que roda no build (a marca no index.html, no manifesto e no ícone; a versão).
```

A dependência só aponta para baixo: `app → features → components/lib` (o ESLint impede o contrário). A
casca (área logada, telas de entrar, criar conta, convite, equipe e sessões) vem de
`@foundation/app-shell`; aqui ficam as permissões (`features/session/model.ts`), o texto de cada papel
(`features/members/model.ts`), a navegação e as rotas que montam as telas.

Dentro de uma feature: regra pura em `model.ts`, chaves de cache em `keys.ts`, consultas e mutações em
`api.ts`, orquestração em hooks `use-*.ts`; a tela só compõe. Filtro de cache sai de `queryFamily(...)`
(`lib/query-keys.ts`), nunca da chave gerada inteira.

### Rotas e dados

Roteamento por código, com a árvore inteira em `app/router.tsx`. A área logada só renderiza depois de
confirmar a sessão. Cada tela é baixada só quando a pessoa chega nela (`lazyRouteComponent`), e o
tamanho de cada uma é conferido no `check` (`scripts/bundle-budget.mjs`). Dado do servidor no TanStack
Query (com as `queryOptions` geradas do contrato), estado com link na URL (validado com zod),
preferências do aparelho no localStorage. Três regras de erro moram no cache, uma vez: ação que falha
vira aviso; leitura que falha mostra o erro no lugar do conteúdo; sessão recusada leva ao login.

### Identidade visual

O visual vem dos tokens (`@foundation/tokens`): componentes usam só os nomes de uso (`bg-primary`,
`font-heading`, `shadow-sm`), nunca cor ou fonte fixa. A marca vem de `lib/brand.ts`: nome, descrição e o
símbolo, desenhado em traços; o build monta dali o título, o manifesto do PWA e o ícone. Para trocar a
identidade: cores, fontes e cantos no `tokens.json` de `frontend/packages/tokens`; nome e símbolo em `brand.ts`.

### Celular

O mesmo app serve o monitor e o celular: abaixo de 768px a barra lateral vira barra de baixo, diálogos
viram gaveta, e alvos de toque crescem com `pointer-coarse:`. Estrutura diferente decide por
`useIsMobile()`; só estilo, por container query ou breakpoint. Nas provas, `window.innerWidth = 390`.

### Provas do front

`renderApp` monta o app de verdade (roteador, cache, casca) contra a API de mentira (MSW). Requisição
que a prova não previu é erro. O stream também é de mentira: `fakeStream.emit("<evento>", payload)` simula
outra pessoa agindo, e os avisos vêm de `@foundation/testing/notifications` (`backend.notifications`).

## Receita: adicionar um módulo

**Backend**

1. `Domain/<Módulo>/`: entidade (`AggregateRoot`, `ITenantOwned`, `IAuditable`), erros e eventos.
2. `Application/<Módulo>/`: um arquivo por caso de uso; o `DbSet` em `IAppDbContext`.
3. `Infrastructure/Persistence/Configurations/`: o mapeamento (índices começando por `tenant_id`) e o
   `DbSet` no `AppDbContext`; gere a migration.
4. `Api/Endpoints/<Módulo>Endpoints.cs`: rotas com `RequirePermission(...)`, registradas em `Program.cs`.
   Permissão nova em `Domain/Identity/Permissions.cs` (e no front, `features/session/model.ts`).
5. Provas de integração, incluindo a de isolamento entre empresas e, em toda lista, a de N+1: o número de
   consultas (`response.DatabaseQueries()`) não cresce com o tamanho dela. `dotnet build` regenera o contrato.

**Front**

6. `pnpm gen:api`.
7. `features/<módulo>/`: `model.ts`, `keys.ts`, `api.ts`, `components/`.
8. A tela em `app/routes/`, a rota em `router.tsx` (sob demanda), o item em
   `features/navigation/model.ts` (e em `MOBILE_TAB_ORDER`, se for para a barra de baixo) e o orçamento em
   `scripts/bundle-budget.mjs`.
9. Uma prova de tela inteira em `app/<módulo>.test.tsx` e as rotas da API de mentira em `test/`.
10. Tempo real: o evento em `features/stream/contract.ts` e um `reactTo<Módulo>Events` (invalida o cache),
    ligado em `app/create-app.ts`. Aviso novo: o tópico em `features/notifications/topics.ts`.
11. Notas no registro: o tipo em `Application/Notes/AppNoteTargets.cs` e o `NotesPanel` na tela dele (ver
    "Arquivos e notas").
12. Etiquetas e visões na lista: o escopo e a lista em `Application/Organize/AppLists.cs`, o `ItemLabels` no
    módulo e o `LabelsEditor`/`SavedViewsMenu` na tela (ver "Etiquetas, visões salvas e ajuda").
13. Auditoria: o nome em `AuditNames`, o rótulo e as partes em `AuditSetup`, as palavras em
    `features/audit/dictionary.ts` e o `RecordAudit` ao lado das ações do registro (ver "Auditoria de mudanças").
14. A busca da paleta: o `IRecordSource` do registro e o ícone dele (ver "Busca").
15. A ajuda da tela nova em `help/screens/` (e, se mudou o que a pessoa vê, uma novidade em `help/news/`).
