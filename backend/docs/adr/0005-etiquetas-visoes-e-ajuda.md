# ADR 0005: etiquetas, visões salvas e ajuda da plataforma

- Data: 2026-10-25
- Situação: aceita

## Contexto

Todo app de lista precisa de etiquetas, visões salvas, uma paleta de comandos e ajuda dentro do app. As regras são as mesmas;
só mudam os lugares (as listas) e os textos.

## Decisão

Três pacotes, cada um com o seu `AspNetCore`. Na casca, `@foundation/app-shell` ganha as telas (etiquetas, visões, paleta e ajuda).

### `Foundation.Labels`

- **Os lugares onde as etiquetas valem são escopos do app** (`LabelScope("task", "Tarefas")`), gravados como `text[]` no grupo. O grupo só aceita escopo registrado.
- **"Obrigatório" é um sinal, não uma regra de fluxo.** O grupo diz que é obrigatório; o app decide quando cobra (ao avançar, ao fechar) chamando `LabelRules.CheckRequiredAsync`.
- **A marcação tem tabela da plataforma** (`label_assignments`: escopo, registro, etiqueta), com `ItemLabels` para ler, trocar (devolvendo o que entrou e saiu, para o histórico do app) e filtrar. O app que já guarda em tabela própria continua com ela, usa `LabelRules` para conferir a escolha e conta o uso por `ILabelUsage`.
- **A rota de pôr etiqueta num registro é do app**, porque só ele sabe quem pode mexer no registro. O catálogo tem rotas prontas, com três permissões do app: ver, criar etiqueta solta e gerenciar.
- **As cores são da plataforma** (`PaletteColor`, no `Domain`): nomes gravados como texto.

### `Foundation.Views`

A visão guarda os parâmetros do endereço da tela: o filtro é do front, a API só guarda. As listas com visão são do app (`ViewsOptions.Boards`), gravadas como texto. Quem cuida das visões da equipe é uma permissão do app; a rota lê a permissão da sessão e passa ao serviço.

### `Foundation.Help`

O estado da ajuda de cada pessoa (cartão fechado, última novidade) e os primeiros passos. Cada passo é uma classe do app (`ISetupStep`), que recebe por injeção o que precisa para saber se está pronto: o pacote não conhece o banco do app.

O texto da ajuda (artigos em Markdown no repositório do app) não passa pela API: é compilado no build do front.

## Consequências

- O app gera a migration das tabelas (`label_groups`, `labels`, `saved_views`, `help_states`).
- App novo liga as três coisas sem escrever regra: só os escopos, as listas, as permissões e os passos.
