# app-foundation

Monorepo com a base (`backend/`, `frontend/`) e os apps (`apps/`). Interface em português do Brasil; identificadores em inglês;
comentários em português. Leia [docs/arquitetura.md](docs/arquitetura.md) antes de mudança estrutural.

## Comandos

- App novo: `node scripts/new-app.mjs <id> --name Nome --description "..."`. Nunca copie um app à mão.
- Provas: `scripts/check.sh [backend|frontend|template|app <id>]`. Rode a parte que mudou antes de dar algo por pronto.
- Serviços das provas: `eval "$(scripts/test-services.sh)"`; `scripts/test-services.sh --stop` ao terminar.
- Publicar: `deploy/deploy.sh <app> <servidor>` ou o workflow Deploy. Os dois usam o mesmo script: mudou um, vale para o outro.

## Regras

- **Clean Architecture**: dependência só aponta para dentro (Api e Worker, Infrastructure, Application, Domain). O domínio não conhece
  framework, banco nem tela. As provas de arquitetura quebram o build se alguém violar.
- **App não referencia app.** Conversam por evento, comando ou HTTP autenticado. Cada app tem o próprio banco.
- **O que serve a mais de um app vai para a base**, no mesmo PR; a base não conhece app nenhum.
- **Mudou a base, confira o modelo**: `template/` tem que continuar gerando um app verde (`scripts/check.sh template`).
- **Caso de uso devolve `Result`**; falha de negócio é `Error` com código estável, não exceção.
- **Toda entidade de empresa é `ITenantOwned`**; nunca filtre por empresa à mão.
- **Toda mudança é auditada**; o que grava por fora do contexto diz por quê num comentário `// Auditoria:`.
- **Evento é gravado na outbox, na mesma transação**, e todo consumidor é idempotente.
- **Pense na tela inteira**: loading, erro, vazio, teclado, leitor de tela e celular.
- **Segredo nunca entra no repositório**: `dotnet user-secrets` em desenvolvimento, variável de ambiente no servidor.
- **Teste acompanha a mudança**: regra no domínio, caso de uso por integração, tela por `renderApp`.
- **Texto de tela, comentário e doc curtos**, em português direto.
- **Commit e PR sem linhas de atribuição** (Co-Authored-By, "Generated with").
