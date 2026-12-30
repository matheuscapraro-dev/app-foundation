# Interface compartilhada (`@foundation/*`)

| Pacote | O que é |
| --- | --- |
| `packages/tokens` | Cores, fontes, sombras e cantos: `src/tokens.json` gera o CSS e os tipos (`pnpm gen:tokens`) |
| `packages/ui` | Componentes sobre Base UI e Tailwind 4, sem regra de app |
| `packages/app-shell` | A casca: login, equipe, avisos, auditoria, notas, etiquetas, busca, ajuda, tempo real e as configurações |
| `packages/testing` | A API de mentira (MSW) e as ferramentas das provas |
| `packages/help-content` | Compila os textos de `help/` de cada app |
| `packages/config` | TypeScript e ESLint |

- **Componente que sabe de um assunto de negócio não mora aqui**: fica no app.
- **Cor, fonte e sombra só por token.** Cor nova entra em `tokens.json`. A identidade é a paleta `foundation` (cor de marca e
  ardósia); troque os valores ali para dar outra cara ao produto.
- **Profundidade, não linha**: o chão é `bg-canvas`, a superfície é `bg-card` ou `surface`, com sombra, e o que flutua é `bg-popover`.
- **Acessibilidade é parte do pronto**: foco visível, nome para o leitor de tela, teclado, contraste e o celular.
- Componentes usam a prop `render`, não `asChild`.
- `scripts/check.sh frontend` na raiz antes de dar algo por pronto.
