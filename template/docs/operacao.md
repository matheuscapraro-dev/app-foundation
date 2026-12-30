# Operação do TemplateApp

| O quê | Onde |
| --- | --- |
| Saúde | `/health/live` (processo), `/health/ready` (banco) e `/health/dependencies` (NATS) |
| Imagens | `ghcr.io/<dono>/<repositório>/templateapp-{api,worker,web}:<sha>` |
| Logs, traces e métricas | `service.name` = `templateapp-api`, `templateapp-worker` |

O caminho de uma mudança até o servidor, pelo GitHub ou pela máquina, é o mesmo de todos os apps: `docs/operacao.md`
na raiz do monorepo.

## Configuração

Toda chave de `appsettings.json` pode vir do ambiente, com `__` no lugar de `:`.

| Variável | Para quê |
| --- | --- |
| `ConnectionStrings__Database` | O Postgres do app |
| `Auth__Providers__microsoft__Authority` | `https://login.microsoftonline.com/<tenant-id>/v2.0`, sempre com o id do diretório |
| `Auth__Providers__microsoft__ClientId` / `ClientSecret` | O registro do app no Microsoft Entra ID |
| `Auth__AllowSelfSignup` | Se quem entra sem convite pode criar uma empresa |
| `App__BaseUrl`, `Security__AllowedOrigins__0` | O endereço público do front |
| `Nats__Url`, `Nats__Username`, `Nats__Password` | O barramento; sem a URL ele fica desligado |
| `Email__Provider`, `Email__Brevo__ApiKey` | O envio de e-mail (`Log` só escreve no log) |
| `Mcp__Enabled` | Liga o `/mcp` |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | O coletor OpenTelemetry |

## Migrations

A imagem nova aplica as migrations antes de atender (`Database:MigrateOnStartup`). Mudança que quebra a versão
anterior vai em duas entregas: primeiro a que as duas versões aceitam, depois a limpeza. É isso que deixa o
rollback de imagem seguro.
