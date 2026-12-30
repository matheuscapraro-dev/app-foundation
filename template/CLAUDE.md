# TemplateApp

App deste monorepo: back-end .NET 10 em `api` (API + worker) e front em `web` + `api-client`. Produto e interface em
português do Brasil; identificadores de código em inglês; comentários em português. As regras de todos os apps estão no
`CLAUDE.md` da raiz; aqui fica o que é deste.

Leia [docs/arquitetura.md](docs/arquitetura.md) antes de mudanças estruturais (tem a receita para adicionar um módulo) e
[docs/operacao.md](docs/operacao.md) para configuração. Rota, papel, integração, segredo ou dado pessoal novo: atualize
[docs/modelo-de-seguranca.md](docs/modelo-de-seguranca.md) no mesmo PR.

## Comandos

Back-end (`api`):

- `dotnet build`: avisos são erros; também regenera `openapi/templateapp-api.json`.
- `dotnet test`: precisa de Postgres. Sem Docker: `eval "$(../../../scripts/test-services.sh)" && dotnet test`.
- Migration: `dotnet ef migrations add Nome --project src/TemplateApp.Infrastructure --startup-project src/TemplateApp.Infrastructure --output-dir Persistence/Migrations`.

Front (raiz do repositório):

- `pnpm check`: tipos, lint, provas, build, tamanho por tela e formatação. Rode antes de dar algo por pronto.
- `pnpm --filter @templateapp/api-client generate`: regenera o cliente a partir do contrato, depois de mudar endpoints ou DTOs (e do `dotnet build`).

## Regras que não são óbvias pelo código

- **O que não é deste app vem da base** (`backend/src/Foundation.*`, `frontend/packages/*`): melhoria nessas peças é feita lá, no mesmo PR, nunca copiando o código para cá.
- **Mudou a API, regenere e commite os gerados**: `api/openapi/templateapp-api.json` e `api-client/src/generated`. O CI falha se estiverem defasados. Nunca edite um gerado à mão.
- **Todo caso de uso devolve `Result`/`Result<T>`** e fica em um arquivo com Command/Query, Validator e Handler. Falha de negócio é `Error` com código estável, não exceção.
- **Toda entidade de negócio implementa `ITenantOwned`.** Nunca filtre por empresa à mão nem preencha `TenantId`. Ignorar o filtro só com `IgnoreQueryFilters([QueryFilters.Tenant])` e um comentário dizendo por quê.
- **Endpoints exigem permissão** (`RequirePermission`), nunca papel. Endpoint público precisa de `AllowAnonymous` explícito. Permissão nova entra em `Domain/Identity/Permissions.cs` e em `web/src/features/session/model.ts`.
- **Login só pelo provedor de identidade** (OIDC conduzido pela API, `Auth:Providers:microsoft`; ver o README). Provas de integração entram pelo provedor de identidade de mentira do `Foundation.Identity.Testing` (`TestClient.RegisterAsync`, `SignInAsync`).
- **E-mail nunca sai na requisição**: o caso de uso levanta um evento e um handler (no worker) envia por `IEmailSender`. Segredos só em `dotnet user-secrets` ou variável de ambiente.
- **Evento de domínio precisa de `[DomainEvent("assunto.acontecimento")]`** e handlers idempotentes.
- **API e worker são processos separados** que não se referenciam. Trabalho em segundo plano novo entra como serviço na Infrastructure e é ligado no `WorkerHost`.
- **Trabalho de fundo é rastreado**: um `WorkTelemetry.Start(logger, "templateapp.<operação>", traceParent)` (`WorkScope`) por item (fila, entrega, sincronização, checagem), com o traceparent de quem originou quando houver, contexto só com ids (`TelemetryTags` e `templateapp.<coisa>.id`, nunca conteúdo) e código de erro estável (`Failed("<código>")`). Dá rastro, contexto nos logs, linha de resumo e a métrica `foundation.work.duration`.
- **Evento para outro serviço é contrato**: entra em `Foundation.Contracts` e em `backend/catalog.json`, e sai por `Infrastructure/Bus/BusSetup.cs`. Ver `backend/docs/mensageria.md`.
- **Evento do stream é dica, não dado**: só ids, nada sensível. Nome novo entra na Application **e** em `web/src/features/stream/contract.ts`.
- **Avisos são da plataforma**: o app registra o tipo (`AppNotificationKinds`), escreve o texto (`AppNotificationRenderer`) e avisa por `INotifier` num handler de evento; nunca grava aviso à mão. Ver "Avisos" em `docs/arquitetura.md`.
- **Notas e arquivos são da plataforma**: registro com notas entra em `Application/Notes/AppNoteTargets.cs` (quem lê e escreve, nome e caminho) e a tela usa o `NotesPanel` da casca; arquivo sobe direto ao storage pelo `FileUploads`, nunca pela API. Ver "Arquivos e notas" em `docs/arquitetura.md`.
- **A busca é da plataforma**: tipo de conteúdo novo (o texto de um registro, um comentário) entra como fonte em `Infrastructure/Search` (`ISearchSource`) e o handler do evento dele chama `SearchIndex.RefreshAsync`. Ver "Busca" em `docs/arquitetura.md`.
- **Etiquetas, visões salvas e ajuda são da plataforma**: escopo e lista novos em `Application/Organize/AppLists.cs`, passo de primeiros passos em `Application/Help/AppSetupSteps.cs`. **Mudou uma tela, um termo ou uma ação, mude o texto em `help/` no mesmo PR** (a prova da ajuda falha com tela sem artigo). Ver "Etiquetas, visões salvas e ajuda" em `docs/arquitetura.md`.
- **Agentes entram por `/mcp`** (token do provedor de identidade, nunca o cookie): ferramenta nova é um método em `Api/Mcp/AppTools.cs` que exige a permissão e chama o caso de uso pelo `ISender`.
- **Camadas do front**: `app → features → components/lib`. Só `app/` importa de `features/`. O lint impede o contrário.
- **Nada de cor fixa em componente**: só os nomes dos tokens (`bg-primary`, `text-muted-foreground`). Cor nova entra no `tokens.json` de `frontend/packages`.
- **Profundidade, não linha**: o chão é `bg-canvas`, a superfície é `bg-card` (ou o utilitário `surface`) e o que flutua é `bg-popover`. Caixa com borda solta na página diz o próprio fundo..
- **O registro se acha pelo `Ctrl K`**: tipo de registro principal novo entra como `RecordSource` em `web/src/features/palette/record-sources.ts`, chamando a mesma rota de lista que a tela usa (nunca uma rota feita para a paleta).
- **Lista em tabela ordena pelo título da coluna** com `SortableHead` e `lib/table-sort` de `frontend/packages`, com a ordem na URL (`sort`). Lista paginada no servidor só ordena pelas colunas que a rota sabe ordenar, nunca no navegador.
- **Formulário em janela fica dentro de um `<form>`**: é assim que `ResponsiveDialog` e `RecordDialog` percebem o que foi digitado e perguntam antes de descartar num fechamento sem querer.
- **O nome e o símbolo do produto só existem em `web/src/lib/brand.ts`**: em tela use `brand.name` ou `<Logo />`.
- **Sessão, conta e equipe vêm da casca da plataforma** (`@foundation/app-shell`). Aqui ficam as permissões, o texto de cada papel e as rotas que montam as telas.
- **Download de lista é da casca** (`@foundation/app-shell/export/*`, desde a 0.24): toda lista de negócio ganha um `ExportButton` com `iconOnly` nas ações do `PageHeader`, que abre a janela "Baixar" (o que está na tela ou tudo, Excel formatado, PDF ou CSV, período, colunas e abas). Em `features/<x>/export.ts` fica uma função que devolve um `SheetExport`: as colunas, com o valor cru e o tipo (`kind: "currency"`, `"date"`…), e os recortes com as fontes paginadas; ela é carregada por `import()` dentro do `load`. Na prova, `captureDownloads` de `@foundation/testing/downloads`. Nunca arquivo escrito à mão.
- **Tela é carregada sob demanda** (`lazyRouteComponent`) e entra em `web/scripts/bundle-budget.mjs`.
- **Prova de tela usa `renderApp`** (app inteiro + rede de mentira). Requisição não prevista pela prova é erro.
- **Componentes são sobre Base UI**: usa-se a prop `render`, não `asChild`. Para navegar com cara de botão, `ButtonLink`.
- **Mensagens para a pessoa em português**, sem vazar detalhe técnico; decisões no código pelo `code` do erro.
- **Commit e PR sem linhas de atribuição** (Co-Authored-By, "Generated with").
