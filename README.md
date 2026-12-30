# app-foundation

Base para criar apps e microsserviços: .NET 10, Postgres, NATS e React, com login, auditoria, mensageria e deploy já resolvidos.

```
backend/    Foundation.*: camadas, persistência, identidade, auditoria, mensageria, MCP, observabilidade
frontend/   @foundation/*: tokens, componentes, casca do app e kit de provas
template/   O app que serve de modelo (API, worker, front, provas, docs)
apps/       Os apps, cada um com banco, imagens e deploy próprios
deploy/     O servidor (proxy, Postgres, NATS) e a publicação dos apps
scripts/    new-app.mjs, check.sh, test-services.sh
docs/       Arquitetura e operação
```

## Começar

Precisa de .NET SDK 10, Node.js 22 ou mais novo, pnpm (`corepack enable`) e, no Windows, o Git Bash. O Docker ajuda no
desenvolvimento e é preciso para publicar.

```bash
pnpm install
node scripts/new-app.mjs pedidos --name Pedidos --description "Os pedidos da empresa."
pnpm install                              # liga o app ao workspace
pnpm exec prettier --write apps/pedidos
```

O README do app novo (`apps/pedidos/README.md`) diz como ligar o login da Microsoft e rodar.

## O que já vem

- **Login pela Microsoft** (Entra ID, OIDC conduzido pela API), empresas, equipe, papéis, convites e sessões revogáveis.
- **Auditoria** de toda mudança: quem, quando, antes e depois, com tela e restauração.
- **Mensageria** entre serviços: outbox e inbox transacionais, contratos versionados, retentativas, fila de falhas e
  permissões por app.
- **Chamadas entre serviços** autenticadas, em nome da pessoa.
- **Avisos, tempo real, notas, arquivos, etiquetas, visões salvas, busca e ajuda**, no backend e na tela.
- **Entrada para agentes** (MCP) com as mesmas permissões da tela.
- **Observabilidade** com OpenTelemetry, do clique ao evento.
- **Provas** de arquitetura, de integração com serviços de verdade e de tela inteira.

## Provas

`scripts/check.sh` faz tudo; `scripts/check.sh backend`, `frontend`, `template` ou `app <id>`, só uma parte. O GitHub Actions roda o
mesmo script. Os serviços sobem sem Docker (`scripts/test-services.sh`; `--stop` desliga).

Mais em [docs/arquitetura.md](docs/arquitetura.md) e [docs/operacao.md](docs/operacao.md).

## Licença

[MIT](LICENSE).
