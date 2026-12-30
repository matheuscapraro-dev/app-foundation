# Modelo de segurança do TemplateApp

> Esqueleto gerado pelo modelo de app. Preencha cada seção antes do primeiro deploy em prod e revise
> sempre que o checklist da seção 10 pedir. Onde está escrito **Responder**, troque a pergunta pela
> resposta, com `arquivo:linha` do código que comprova. O que já vem da plataforma não se repete aqui:
> aponte para o modelo dela.

## 1. Escopo

| Item | Valor |
| --- | --- |
| Commit lido | **Responder**: o hash da `origin/main` e a data |
| Versões | `Foundation.*` e `@foundation/*` em uso (`api/Directory.Packages.props`, `package.json`) |
| O que vem da plataforma | Login, sessão e cookie, empresas e organizações, vínculos e papéis, convites, MCP, tempo real, avisos, notas, arquivos, outbox, Data Protection, e-mail, contratos do barramento: [modelo da base](../../../backend/docs/modelo-de-seguranca.md) |
| O que vem da infra | Servidor, proxy, Postgres, NATS, segredos, deploy, redes e backups: **Responder** |
| O que este documento cobre | O que é do TemplateApp: as entidades, as rotas, as ferramentas MCP, as integrações e os eventos próprios |

## 2. Visão geral

**Responder**: o diagrama com os componentes do app e as fronteiras de confiança. Comece por este e
acrescente as integrações do app.

```mermaid
flowchart LR
  B[Navegador] -- "cookie de sessão" --> C[Caddy] --> API[templateapp-api]
  AG[Agente MCP] -- "Bearer do provedor de identidade" --> C
  API --- DB[(templateapp no Postgres)]
  W[templateapp-worker] --- DB
  API -- OIDC --> Z[provedor de identidade]
  W -- "e-mail" --> BR[Brevo]
  B -- "link assinado" --> S3[(Storage)]
```

## 3. Atores e confiança

Os papéis Owner, Admin, Manager e Agent, o portador de convite, o agente pelo MCP e o provedor de identidade são da
plataforma (seção 3 do modelo dela). Aqui vai o que eles podem **neste app**.

| Papel | Permissões (`Domain/Identity/Permissions.cs`) | O que pode fazer no app |
| --- | --- | --- |
| Owner | **Responder** | **Responder** |
| Admin | **Responder** | **Responder** |
| Manager | **Responder** (no modelo é o Agent mais `audit:read`: defina o resto antes das primeiras telas) | **Responder** |
| Agent | **Responder** | **Responder** |
| Agente MCP | O papel da pessoa na empresa | **Responder**: as ferramentas em `Api/Mcp` e a permissão de cada uma |

- **Responder**: há máquinas próprias do app (webhooks, integrações, jobs, usuário no NATS)? Como cada
  uma se autentica?
- **Responder**: alguém vê só uma parte dos registros da empresa (só os dele, só os do time)? Onde isso é
  conferido?

## 4. Ativos

| Ativo | Classificação (pessoal/LGPD, segredo, interno) | Onde fica | Proteção |
| --- | --- | --- | --- |
| **Responder**: cada entidade do domínio com dado pessoal | | | |
| **Responder**: cada segredo do app (tokens de integração, chaves de API) | segredo | | |
| Arquivos enviados pela tela | pessoal | Storage | Plataforma (`FileUploads`) |
| Auditoria de mudanças (`audit_entries`): quem mudou cada registro, quando, com o valor de antes e o de depois, mesmo depois de excluído; guardada para sempre | interno; pessoal no nome de quem fez e no que o registro tiver | Banco do app | Plataforma (ADR 0012): só com `audit:read`, só da empresa, ninguém altera; o pedido da pessoa de apagar os dados anonimiza os valores (`AuditAnonymizer`) |

- **Responder**: o app guarda segredo de terceiros (token OAuth, senha)? Ele passa pelo Data Protection
  (`AddFoundationDataProtection`, com o certificado `DataProtection:Certificate` entregue pela infra)?
- **Responder**: por quanto tempo cada dado pessoal fica guardado, e como uma pessoa é apagada ou
  anonimizada?

## 5. Fronteiras e fluxos

As entradas da plataforma (`/auth`, `/members`, `/invitations`, `/team`, `/stream`, `/notifications`,
`/notes`, `/labels`, `/saved-views`, `/help`, `/mcp`, health) estão no modelo dela.

| Entrada do app | Autenticação | Autorização | Evidência |
| --- | --- | --- | --- |
| **Responder**: cada grupo de rotas em `Api/Endpoints` | sessão | `RequirePermission(...)` + regra por recurso | |
| **Responder**: webhooks e rotas `AllowAnonymous` | assinatura? | | |
| **Responder**: outros consumidores e publicações no NATS | usuário do app | `backend/catalog.json` | |
| **Responder**: jobs do worker | processo interno | empresa do evento | |

## 6. Ameaças por fronteira (STRIDE)

Uma tabela por fronteira da seção 5. Risco residual: Baixo, Médio ou Alto.

### 6.1 Rotas do app

| Ameaça | Controle hoje (`arquivo:linha`) | Risco residual |
| --- | --- | --- |
| E: ver ou mudar registro de outra empresa | Filtro e barreira de escrita da plataforma (`ITenantOwned`) | **Responder** |
| E: ver ou mudar registro da mesma empresa sem direito (outro dono, outro time) | **Responder** | |
| E: rota sem `RequirePermission` | **Responder**: a prova que confere | |
| T: entrada maliciosa (validação, tamanhos, HTML) | **Responder** | |
| D: rota cara sem limite próprio | **Responder** | |

### 6.2 MCP

| Ameaça | Controle hoje (`arquivo:linha`) | Risco residual |
| --- | --- | --- |
| E: ferramenta sem a permissão do REST equivalente | **Responder** | |
| I: resposta grande demais ou com dado que a tela não mostraria | **Responder** (`Mcp:MaxItems`) | |
| T: ferramenta de escrita sem confirmação | **Responder** | |

### 6.3 Integrações, webhooks e barramento

**Responder**: uma tabela por integração (quem chama, como prova quem é, o que acontece se o segredo
vazar, que dado pessoal sai do app).

## 7. Controles transversais

A tabela "O que a plataforma garante e o que fica com o app" do modelo da plataforma (seção 7) é a
base. Responda o que fica com o app:

- **Autorização por recurso**: **Responder**: onde o app confere que a pessoa pode ver ou mudar aquele
  registro, além da permissão da rota.
- **Isolamento entre empresas**: **Responder**: toda entidade de empresa implementa `ITenantOwned`? Há
  `IgnoreQueryFilters`, SQL cru, `ExecuteUpdate/Delete` ou busca fora do EF? Cada um, com o filtro de
  empresa que usa.
- **Notas**: **Responder**: `AppNoteTargets` devolve `None` para quem não vê o registro? (A menção avisa
  qualquer membro com o título e um trecho da nota: veja o modelo da plataforma.)
- **Arquivos**: **Responder**: quem pode baixar cada uso de arquivo, conferido antes de assinar o link.
- **Tempo real**: **Responder**: os eventos publicados levam só ids e a permissão certa?
- **Segredos**: **Responder**: `AddFoundationDataProtection` está ligado? Que variáveis `APP_ENV_*` o app
  usa, e nenhuma é chave reservada da plataforma?
- **E-mail**: **Responder**: `Email:Provider=Brevo` em acc e prod?
- **Logs**: **Responder**: nada de corpo, token ou dado pessoal em log, trace ou `WorkScope`.
- **Cabeçalhos e CSRF**: vêm da plataforma e do front do modelo; **Responder** só se o app mudou algo
  (CSP, `AllowAnonymous` com escrita, outra origem).
- **Dependências**: o CI do modelo roda `--vulnerable`, `pnpm audit` e gitleaks; **Responder** se o app
  acrescentou dependência sensível (SDK de terceiro, parser).

## 8. Riscos aceitos

| Risco | Motivo |
| --- | --- |
| **Responder** | |

## 9. Plano de correção

| Item | Severidade | Depende de | Situação |
| --- | --- | --- | --- |
| **Responder** | | | |

Inclua os itens abertos do modelo da plataforma que valem para este app.

## 10. Como manter

Revise este documento quando entrar rota nova (sobretudo anônima ou servidor a servidor), papel ou
permissão nova, integração nova, segredo novo, evento novo no barramento ou dado pessoal novo.

Checklist do PR:

- [ ] Rota nova com `RequirePermission` e regra por recurso, ou o motivo do `AllowAnonymous` escrito.
- [ ] Entidade nova de empresa implementa `ITenantOwned`; nenhuma consulta fora do filtro sem motivo.
- [ ] Ferramenta MCP nova checa a mesma permissão da rota e respeita `Mcp:MaxItems`.
- [ ] Nada de token, corpo ou dado pessoal em log, evento de domínio, de tempo real ou do barramento.
- [ ] Segredo novo pela infra ou por `APP_ENV_*`, nunca no repositório; protegido pelo Data Protection
      quando guardado no banco.
- [ ] Este documento atualizado no mesmo PR.
