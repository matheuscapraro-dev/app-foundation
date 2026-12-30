# ADR 0012: auditoria de mudanças

- Data: 2026-12-25
- Situação: aceita

## Contexto

O que a plataforma dava a todo app era o carimbo de quem criou e de quem alterou por último (`IAuditable`),
sobrescrito a cada gravação e não preenchido na exclusão. Cada app montou o próprio histórico à mão, em
formatos diferentes, cobrindo só o que alguém lembrou de registrar: um app sem histórico nenhum, outro que
perde o histórico junto com o registro excluído, vários sem rastro de quem trocou um arquivo ou um texto.
A empresa precisa saber, de qualquer registro, quem mudou, quando e o quê, sem depender de cada caso de uso.

## Decisão

- **Duas camadas, e as duas ficam.** A atividade de cada app (a história legível do negócio, escrita pelo
  agregado) continua do app. A auditoria é a rede por baixo: completa, automática e igual em todos.
- **Gravada por um interceptor do `SaveChanges`**, na mesma transação da mudança. O caso de uso não chama
  nada. O `AuditInterceptor` entra por último na lista do contexto, para ver o que os outros interceptores
  ainda mudam.
- **Ligada por padrão.** Toda entidade do modelo é auditada. Fica de fora o que for marcado: `[NotAudited]`
  na classe (filas, sessões, índices, projeções) ou `options.Ignore<T>()`, e os namespaces de biblioteca. Um
  campo sai com `[NotAudited]` na propriedade. Esquecer de marcar gera linha a mais, nunca linha a menos.
- **Uma tabela, `audit_entries`, só de inserção e sem chave estrangeira para o registro**, para sobreviver à
  exclusão dele. O interceptor recusa gravação que altere ou remova uma linha.
- **Campo a campo, com antes e depois**, num `jsonb`. Na criação, os campos preenchidos; na exclusão, o
  retrato do que havia. Chave, empresa, carimbos e marca de concorrência não entram. Gravação que não muda
  campo que interesse não vira linha.
- **Valor composto é mudança do dono.** Um tipo próprio de um só vira `Endereco.Cidade`; a linha de uma
  lista própria entra inteira, antes e depois, no campo da lista.
- **Nome estável, não o da classe.** O app dá o nome (`deal`); sem ele, o nome da classe em minúsculas com
  hífen. Renomear a classe não separa o passado do futuro.
- **Raiz.** O app diz a que registro maior um registro pertence (`PartOf<Deal>(x => x.DealId)`), e a
  leitura da raiz traz tudo o que é dela. A linha sobe de dono em dono até o
  último (desde a 0.53), pelos que estão carregados na mesma gravação.
- **Campo sensível nunca tem o valor gravado.** `[AuditMasked]`, `Mask(...)` ou o nome (senha, segredo,
  token, credencial) fazem a linha dizer só que mudou.
- **Autor com tipo e origem.** Pessoa, agente, automação, integração, sistema ou carga, com o id, o nome
  como estava e por onde veio. O padrão sai do autor do escopo (`ActorScope`, no pacote Application) e, sem
  ele, da pessoa do `ICurrentActor`; o `AuditScope.ActAs` troca à mão quando nenhum dos dois serve.
- **O autor entra sozinho pelas portas que a plataforma conhece.** Quem chega pelo `/mcp` é um agente a pedido
  da pessoa do token (`McpOptions.AgentName` diz o nome); quem chega por `/api/svc` é outro app, com a pessoa
  em nome de quem chamou, quando há. Cada porta é um `IActorSource`.
- **O autor viaja com o evento de domínio.** A outbox guarda quem causou cada evento (coluna `actor`), e o
  processador o leva ao escopo de quem trata. A reação ao que um agente ou outro app pediu sai em nome
  dele; a reação ao que a pessoa fez na tela é do sistema (ninguém pediu a consequência), com a pessoa
  guardada como causa (`ActorStamp.AsCause`): a trilha diz "sistema" e de quem foi a ação que levou a isso.
  Autoria não é acesso: no worker ninguém está logado, e o app que credita a causa num histórico dele lê
  o `ActorScope` ali, sem mexer em quem está logado.
- **Volume sob controle do app.** `AuditScope.Use(Summary)` guarda uma linha por registro sem campo a campo
  (cargas); `Off` não guarda nada (reconstruir uma projeção).
- **O que passa por fora do contexto é registrado à mão.** `ExecuteUpdate`, `ExecuteDelete` e SQL direto não
  passam pelo interceptor: quem usa chama `AuditTrail.Record`, que também serve às ações que não mudam dado
  (exportar, revelar, enviar).
- **Leitura dentro da empresa, sob permissão própria.** `AuditReader` e `GET /audit` nunca cruzam empresas.
  Como a trilha mostra valores antigos, o app pode dar a regra de leitura do registro (`IAuditAccess`): quem
  não abre o registro recebe o mesmo de um registro que não existe.

## Consequências

- O app que adota ganha a trilha de tudo de uma vez, e paga uma inserção a mais por registro mudado, na
  mesma transação.
- Não há passado: a trilha começa quando o app liga.
- A trilha é por app, no banco dele. O que nasce num app e chega a outro aparece nos dois, ligado pelo
  `TraceId`.
- Texto longo é guardado inteiro até `MaxTextLength` (20 mil caracteres) e cortado, com marca, acima disso.
  Conteúdo binário não entra: só o tamanho.
- Tabelas de junção sem classe própria e chaves geradas pelo banco na inserção ficam sem linha.
- A trilha só cresce enquanto o app não der um prazo (ver "Operação").

## Exclusão lógica

Os registros principais de cada app não saem do banco quando alguém os exclui. Quais são é decisão do
app; a peça é uma só:

- **A entidade declara `ISoftDeletable`** (`DeletedAt`, `DeletedBy`, com `private set`), e o
  `PlatformDbContext` dá a ela o filtro nomeado `QueryFilters.Deleted`: o excluído some de toda consulta.
  Para ver os excluídos, ainda dentro da empresa, `IgnoreQueryFilters(QueryFilters.DeletedOnly)`.
- **O caso de uso continua chamando `Remove`.** O `SoftDeleteInterceptor` troca a remoção pela marca de
  quando e quem, como o carimbo faz com a criação. Esquecer de tratar um caminho não apaga nada.
- **Sair de verdade é o que pede uma palavra a mais**: `SoftDeleteScope.Purge(registro)` antes do
  `Remove` (o registro juntado em outro, o apagamento pedido pelo titular).
- **Restaurar** é `context.Restore(registro)` no registro lido sem o filtro.
- **Na trilha**, a exclusão lógica entra como `Deleted`, com o retrato do registro, igual à de quem sai do
  banco, e a volta entra como `Restored`. `DeletedAt` e `DeletedBy` não aparecem como campo mudado.
- **O que pertence ao registro fica como está.** Nada é apagado em cascata, porque não há `DELETE`; o caso
  de uso que exclui não carrega os dependentes (o que o EF já propagou a quem estava carregado não é
  desfeito, só os valores compostos da própria linha).
- **Valor único** é com o app: índice único parcial (`deleted_at IS NULL`) quando o valor pode ser
  reaproveitado, com a conferência na hora de restaurar; índice inteiro quando o valor fica reservado.

## Leitura que não pesa (0.49)

A tela de auditoria lê por três rotas, todas com a mesma permissão e a mesma guarda (`IAuditAccess`):

- `GET /audit/trail`: a trilha em fatias, por cursor (o instante e o id da última linha), sem contar o total. O custo de uma fatia é o mesmo no começo e no fim da trilha. É a que a tela usa; `GET /audit`, por página numerada e com total, fica para quem já a chama.
- `GET /audit/summary`: quantas linhas, de que tipos, de quem e de quando a quando. É o que monta as abas de um registro (os dados dele, as notas, os arquivos) e o filtro por pessoa sem baixar linha nenhuma. Da empresa inteira, olha um período (o pedido ou os últimos 30 dias), nunca a trilha toda.
- Filtros novos nas duas: `parts` (os tipos, separados por vírgula), `actorKind` e `search` (trecho do nome do registro ou de quem fez; o que a pessoa digita é texto, não padrão).

Cada linha guarda o nome que o registro tinha na hora (`entity_label`): o campo que o app apontar com `Entity<T>().Label(...)` ou, por convenção, `Title` ou `Name`. Assim a trilha diz de quem é a linha depois que o registro saiu, e a busca acha pelo nome. Campo protegido nunca vira nome.

O índice `(tenant_id, operation, occurred_at)` atende a tela geral aberta num tipo de operação (as exclusões). Quem sobe para a 0.49 gera a migration: a coluna `entity_label` e esse índice. As linhas antigas ficam sem nome.

O que ficou de fora, de propósito: índice GIN em `changes` (o filtro por campo é raro e o índice encarece toda gravação) e busca dentro dos valores.

## Nomes no lugar de ids e o que nasce dentro do registro (0.50)

Quem lê a auditoria não conhece um id. Na leitura (`AuditReferences`), todo campo que guarda o id de outro registro sai com o nome ao lado (`beforeLabel`, `afterLabel`), e o id continua no valor:

- **Registro do modelo**: o campo com chave estrangeira no EF aponta para um tipo; se ele tem chave única de `Guid` e um campo de nome (`Label`, ou `Title`, `Name`, `FileName` por convenção), o nome vem da tabela dele, numa consulta por tipo e por fatia, incluindo os excluídos que ficam guardados. Para o que já saiu de vez, vale o último nome que a trilha guardou.
- **Pessoa**: o campo que não aponta para um registro e termina em `Id` ou `By` é perguntado ao `IAuditPersonNames` do app.
- **Nome emprestado**: `Entity<T>().LabelFrom(x => x.FileId)` diz que o registro leva o nome de quem ele aponta (o anexo, o do arquivo). A linha que só liga dois registros (chave composta, como a etiqueta posta no pedido) leva sozinha o nome do que não é a raiz.

É resolvido na leitura, e não gravado, por dois motivos: a gravação continua com o custo de uma inserção, e as linhas que já existem ganham os nomes também. O preço é mostrar o nome de hoje, não o da época; o nome da época do próprio registro está em `entity_label`.

`Entity<T>().ListedIn<TPai>(x => x.PaiId)` cobre o registro que tem a própria trilha mas nasce dentro de outro (a venda, na conta): a criação, a exclusão e a restauração dele aparecem também na trilha do pai, e contam no resumo (viram uma aba). As mudanças de campo ficam só na trilha dele. Também é resolvido na leitura, por subconsulta, sem coluna nova. Registro apagado de vez deixa de aparecer no pai; por isso serve para os que têm exclusão lógica.

Sem migration nesta versão.

## Valor composto aberto em partes (0.51)

Um campo que guarda um valor inteiro em `jsonb` (a tabela de custos de um app, os textos de uma proposta)
entrava na trilha como um bloco: o valor todo antes e o valor todo depois, a cada gravação. Para um valor de
centenas de kB, a linha pesa e quem lê não acha o que mudou.

`Entity<T>().Unfold(x => x.Campo)` abre o valor: cada parte que mudou vira um campo, pelo caminho
(`Book.OptionSets.Laser.A`), e o que ficou igual não entra. Os nomes das partes seguem o da propriedade
(primeira letra maiúscula), para o dicionário da tela traduzir como traduz um campo.

- **Lista não se abre** (a menos que os itens tenham nome, abaixo). A posição de uma linha muda quando outra entra, e o caminho por posição deixaria de
  dizer a mesma coisa. A lista que mudou entra inteira, como um campo; a tela mostra o que entrou e o que saiu.
- **É opção por campo**, não o padrão: quem já grava um composto inteiro continua com o mesmo nome de campo.
- **Lista de itens com nome** (0.53): `Unfold(x => x.Fluxos, nameof(Fluxo.Nome))` casa os itens pelo nome e abre
  também as listas de dentro (`Fluxos.Usinagem.Etapas.Cortar.Dias`). O item que entrou ou saiu vai inteiro; se só
  a ordem mudou, vão os nomes. Item sem nome ou nome repetido: a lista entra inteira.
- Acima de dez níveis, o resto entra inteiro. Sem migration.

## Quem pertence por uma referência em texto (0.52)

A nota da plataforma guarda a quem pertence como texto (`app/tipo/id`) e pode ser de tipos diferentes. O
`PartOf<TRaiz>(x => x.Id)` não serve a ela: `Entity<Note>().PartOf(note => note.Target, alvo => ...)` recebe do
app a leitura da referência, que devolve `AuditRoot.Of<T>(id)` ou nulo (a linha fica como a própria raiz). A
referência não aparece como campo.

O nome de quem fez também vem pronto: o padrão de `IAuditPersonNames` lê a tabela de usuários da identidade
da plataforma, quando o contexto do app a tem. O app só registra o seu se guarda as pessoas em outro lugar.

## Operação (0.55)

**Medir antes de decidir.** `AddFoundationAuditMaintenance()`, no worker, mede a tabela de hora em hora
(`foundation.audit.rows`, `foundation.audit.size`) para o painel e o alerta. A contagem é a estatística do Postgres,
porque contar leria a tabela inteira.

**Prazo é opção, e nasce vazio.** Com `Audit:Maintenance:RetentionDays`, a mesma rotina tira o que venceu, de todas
as empresas, em lotes. O mínimo de 30 dias está na validação: um número errado não apaga a trilha inteira.

**Partição por mês fica para quando o tamanho pedir.**  Particionar pede a data na chave primária, uma migration escrita à mão que
recria a tabela em cada app e alguém que crie a partição do mês seguinte; o que ela dá (apagar um mês sem varrer)
só vale numa tabela grande. O alerta de tamanho (5 GB) é o momento de voltar aqui.

**Anonimizar é a única mudança que uma linha aceita.** `AuditAnonymizer.AnonymizeAsync<T>(id)` atende ao pedido de
uma pessoa para apagar os dados dela: tira todo valor, nome, detalhe e motivo das linhas do registro e do que
pertence a ele, e o nome dela onde foi autora. Ficam quem mexeu, quando e em que campo, e uma linha
`audit.anonymized` com quem pediu. Tira tudo, e não só o que alguém marcou como pessoal, porque numa trilha de uma
pessoa quase todo valor é dela, e um campo esquecido seria um vazamento que ninguém vê. Não tem rota: quem decide
se pode é o caso de uso do app. Para registro com exclusão lógica, `EraseAsync` apaga de vez e anonimiza na mesma
transação, com a trilha dos registros à parte que saíram com ele (a conversa de um contato). O que outros registros dizem dela (o
título de uma venda, uma nota da empresa) não entra.

**Agentes leem pela mesma porta.** `.WithFoundationAudit()` soma `audit_summary` e `audit_trail_list` ao `/mcp`, só
leitura, com a permissão e a regra de leitura do registro da tela, valores cortados em 300 caracteres.

## Como o app liga

1. `modelBuilder.AddFoundationAudit()` no contexto, que implementa `IAuditDbContext`; gere a migration.
2. `services.AddFoundationAudit<AppDbContext>(options => ...)` com a permissão de leitura, os nomes e as raízes.
3. `AuditInterceptor` por último em `AddInterceptors(...)`, na API e no worker.
4. `MapFoundationAudit()` no grupo da API e, se o app esconde registros de parte da equipe, um `IAuditAccess`.
5. Uma prova de arquitetura no app que recuse `ExecuteUpdate` e `ExecuteDelete` sem `AuditTrail.Record` ao lado.
6. No worker, `AddFoundationAuditMaintenance()`; no `/mcp`, `.WithFoundationAudit()`.
7. Com exclusão lógica: `ISoftDeletable` nas entidades, `SoftDeleteInterceptor` logo depois do
   `EntityStampingInterceptor`, a migration das duas colunas e a rota de restaurar do app.
