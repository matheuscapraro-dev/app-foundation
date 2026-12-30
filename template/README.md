# TemplateApp

Descrição do app de modelo.

- [Arquitetura e convenções](docs/arquitetura.md): comece por aqui antes de mexer na estrutura
- [Operação](docs/operacao.md)
- [Modelo de segurança](docs/modelo-de-seguranca.md)

```
api/         .NET 10: Domain, Application, Infrastructure, Api (HTTP) e Worker (segundo plano) + provas
api-client/  Cliente da API gerado do contrato OpenAPI
web/         SPA em Vite + React + TanStack, sobre a casca (@foundation/app-shell)
help/        Textos da ajuda dentro do app
docs/        Arquitetura, operação e segurança
```

## Rodando localmente

Precisa de .NET SDK 10, Node.js 22 ou mais novo, pnpm (`corepack enable`) e um Postgres 17.

**1. Banco:** `docker compose up -d` nesta pasta. Sem Docker, aponte `ConnectionStrings__Database` para outro Postgres. As
tabelas são criadas na primeira subida.

**2. Login pela Microsoft.** No [Microsoft Entra ID](https://entra.microsoft.com), em App registrations, crie um registro
"Accounts in this organizational directory only", com o redirect URI (Web) `http://localhost:5391/api/v1/auth/external/microsoft/callback`
e um client secret. Inclua a claim opcional `email` no ID token. Depois, em `api/`:

```bash
dotnet user-secrets set "Auth:Providers:microsoft:Authority" "https://login.microsoftonline.com/<tenant-id>/v2.0" --project src/TemplateApp.Api
dotnet user-secrets set "Auth:Providers:microsoft:ClientId" "<client-id>" --project src/TemplateApp.Api
dotnet user-secrets set "Auth:Providers:microsoft:ClientSecret" "<client-secret>" --project src/TemplateApp.Api
```

O Entra não manda `email_verified`; por isso o app liga `TrustEmail`, que só é seguro com o id de **um** diretório na
`Authority`. Nunca use `common` ou `organizations` com ele ligado.

**3. API** (http://localhost:5391, endpoints em `/scalar`): `dotnet run --project src/TemplateApp.Api`, em `api/`. Em
desenvolvimento ela também entrega os eventos em segundo plano; para rodar como em produção, `Outbox__Enabled=false` na API e
`dotnet run --project src/TemplateApp.Worker`.

**4. Front** (http://localhost:5390): `pnpm install` na raiz do monorepo e `pnpm --filter @templateapp/web dev`.

## Comandos

| O quê | Onde | Comando |
| --- | --- | --- |
| Build (avisos são erros; regenera o contrato OpenAPI) | `api` | `dotnet build` |
| Provas do backend | `api` | `eval "$(../../../scripts/test-services.sh)" && dotnet test` |
| Migration | `api` | `dotnet ef migrations add Nome --project src/TemplateApp.Infrastructure --startup-project src/TemplateApp.Infrastructure -o Persistence/Migrations` |
| Cliente da API, depois de mudar endpoints | raiz | `pnpm --filter @templateapp/api-client generate` |
| Tudo do front | raiz | `pnpm check` |
