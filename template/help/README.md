# Ajuda do app

O texto da ajuda que aparece dentro do app: o painel do `?`, a busca do `Ctrl K`, as dicas `ⓘ` dos campos e o "Saiba mais" das listas vazias. Quem compila é o plugin de `@foundation/help-content` (em `web/vite.config.ts`); o navegador não carrega Markdown.

**Mudou uma tela, um termo ou uma ação, mude o texto aqui no mesmo PR.** A prova `web/vite/help-content.test.ts` falha quando uma rota da área logada fica sem artigo, quando um texto cita um termo, artigo, rota ou passeio que não existe, e quando o cabeçalho de um arquivo está fora do formato.

## Pastas

| Pasta | O que é | Id |
| --- | --- | --- |
| `screens/` | Uma por tela da área logada: para que serve, o que dá para fazer, bom saber | `screens/team` |
| `tasks/` | Como fazer uma tarefa, em passos | `tasks/invite-team` |
| `terms/` | O glossário: o que é cada coisa | `terms/label` |
| `news/` | Novidades, uma por entrega, com a data no nome | `news/2026-10-25-help` |

O id é o caminho sem `.md`. O nome do arquivo é em inglês, em minúsculas com hífen; o texto é em português.

## Cabeçalho

```yaml
---
title: Convidar a equipe # obrigatório, curto, sem ponto final
summary: Cada pessoa entra com a própria conta e um papel. # obrigatório, uma ou duas frases (até 240 caracteres)
routes: [/team] # onde o artigo é sugerido (o caminho como em router.tsx); obrigatório em screens/
permission: users:manage # opcional: quem não tem a permissão não vê o artigo
keywords: [convite, equipe, pessoa] # opcional: palavras que a pessoa pode digitar na busca
date: 2026-10-25 # só em news/
tour: # só em tasks/, opcional: o "Mostrar como" (no máximo cinco passos)
  - anchor: team.invite # o elemento da tela com data-help="team.invite"
    title: "Convide por aqui"
    body: "Escreva o e-mail e escolha o papel."
---
```

Texto com dois-pontos vai entre aspas (`summary: "Isto: aquilo"`), senão o cabeçalho quebra. Rota com parâmetro também: `routes: ["/tasks/$taskId"]`.

## Links

- `[[label]]` ou `[[label|etiquetas]]`: o termo do glossário, como link.
- `[texto](help:tasks/invite-team)`: outro artigo da ajuda.
- `[texto](app:/settings/labels)`: uma tela do app. Link para fora do app não é aceito.

## Passeio e novidades

- O passeio aponta para elementos marcados na tela com `data-help="<nome>"`. Passo cujo elemento não está na tela (celular, permissão) é pulado.
- Cada entrega que muda o que a pessoa vê ganha uma novidade em `news/`. O botão de ajuda mostra um ponto até a pessoa abrir a aba Novidades.
