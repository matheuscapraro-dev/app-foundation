# Backend compartilhado (`Foundation.*`)

Leia o [README](README.md) e as [decisões](docs/adr). As regras gerais estão no `CLAUDE.md` da raiz.

- **A base não conhece app nenhum**, nem em comentário de regra. O que varia por app entra por opção, interface ou callback. Há
  prova em `tests/Foundation.ArchitectureTests`.
- **Domínio e abstrações não dependem de nada**: `Foundation.Domain` e `Foundation.Storage.Abstractions` só usam o runtime;
  provedor, SDK de nuvem e ASP.NET ficam em projetos próprios.
- **Entidade da base não traz migration.** A configuração de EF vem daqui; a migration é gerada em cada app, no mesmo PR.
- **Contrato publicado não quebra**: campo novo é opcional; o resto é versão nova, em paralelo com a antiga. Ver
  [docs/mensageria.md](docs/mensageria.md).
- **`nats/permissions.conf` é gerado** pelas provas, a partir de `catalog.json`: nunca edite à mão.
- **Projeto novo em `src/` precisa de** `<Description>`, entrada no `Foundation.slnx`, na prova de fronteiras e na tabela do README.
