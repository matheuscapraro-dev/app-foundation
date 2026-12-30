# ADR 0006: busca no conteúdo escrito

- Data: 2026-10-26
- Situação: aceita

## Contexto

A busca nas notas e mensagens nasceu num app: um índice derivado no Postgres, por palavras e por significado (pgvector), usado pelos agentes por MCP. Todo app com texto escrito pela equipe precisa dela (notas, comentários de tarefas, conversas), e a versão do app tinha colunas fixas para os registros ligados e uma enumeração fixa de tipos.

## Decisão

Dois pacotes: `Foundation.Search` (índice, consulta e manutenção, sem ASP.NET) e `Foundation.Search.AspNetCore` (`GET /search`).

- **Os tipos de conteúdo são fontes do app** (`ISearchSource`): o tipo (texto gravado), a permissão que a tela exige, como ler um registro (título, texto, quando, caminho na tela e ligações) e a lista de ids para a manutenção. O pacote não conhece o banco do app.
- **As ligações são referências `app/tipo/id`** num `text[]`, no lugar de colunas por tipo. Quem recebe o resultado pede o detalhe por elas, e `RefreshLinkedAsync` refaz os trechos quando o registro ligado muda de nome ou é juntado em outro.
- **Quem pode ver é decidido antes de ordenar.** A permissão de cada fonte vira o rótulo de acesso do trecho, filtrado junto com a empresa nas duas listas (palavras e vetor). Regra além da permissão (a conversa privada de outra pessoa) fica em `HiddenAsync`, depois, sobre poucos trechos; a consulta busca o dobro para não sobrar menos que o limite.
- **O índice é refeito por chamada do app**, nos handlers dos eventos dele: só o app sabe que evento muda que registro. O resto (o que existia antes, o que sumiu sem evento, os vetores) é da manutenção no worker.
- **O vetor é opcional.** Sem pgvector ou sem chave de embeddings, a busca é só por palavras; a coluna e o índice HNSW são criados pela manutenção quando a extensão aparece, sem migration.
- **A rota é do pacote; a ferramenta MCP é do app**, que escolhe o nome, a descrição e o formato da resposta para os agentes dele.

## Consequências

- A tabela é `search_chunks`, com o caminho na tela (`path`) e as referências ligadas (`links`).
- App novo liga a busca com uma fonte por tipo e uma linha nos handlers dos eventos.
