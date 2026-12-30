# Mensageria: eventos e comandos entre serviços

O barramento é o NATS JetStream; o envelope é CloudEvents; os dados de cada tipo têm um JSON Schema versionado. Os exemplos
`sample` e `worker` mostram um fato, um comando e a resposta dele: copie a forma e apague-os quando tiver os seus.

| Onde | O quê |
| --- | --- |
| `backend/catalog.json` | Quem publica, quem pede e quem consome cada tipo, e os consumidores duráveis de cada app |
| `backend/streams.json` | Os streams: assuntos, dono, retenção e limites |
| `backend/schemas/`, `examples/`, `published/` | O contrato de agora, um exemplo de cada e a cópia do que já foi publicado (a prova compara os dois) |
| `backend/nats/permissions.conf` | Gerado do catálogo: o que cada app pode publicar e ler |
| `Foundation.Contracts` | Os records em C#, `MessageTypes`, `Subjects` e a validação |
| `Foundation.Messaging` | Outbox, inbox, consumidores, fila de falhas e métricas |

## Qual usar

| Situação | Mecanismo |
| --- | --- |
| Reagir dentro do mesmo app | Evento de domínio (`[DomainEvent]`, outbox do app) |
| Contar a outros serviços que algo aconteceu | Fato no barramento |
| Pedir trabalho a outro serviço, sem esperar | Comando no barramento |
| Precisar da resposta agora | Chamada HTTP autenticada (`Foundation.ServiceAuth`) |

## Usar num app

```csharp
builder.Services.AddSingleton<INatsConnection>(...);                // a conexão do app, com o usuário dele no NATS
builder.Services.AddFoundationMessaging(options => options.App = "worker");
builder.Services.AddEventConsumer<ContactCreatedHandler>(
    new ConsumerDefinition("worker-contacts", "SAMPLE", [Subjects.AllOf(MessageTypes.SampleContactCreatedV1)]));
builder.Services.AddOutboxDispatcher<WorkerDbContext>();
```

O modelo de app já traz isso pronto em `Infrastructure/Bus/BusSetup.cs`, desligado até `Nats:Url`.

No `DbContext`, `modelBuilder.AddMessagingTables()` e uma migration (de novo a cada versão da biblioteca que mude as tabelas). Para publicar junto com uma mudança, `db.AddToOutbox(message, subject, timeProvider)` antes do `SaveChanges`. No handler, `db.TryClaimInboxAsync(...)` no começo; se devolver falso, a mensagem já foi processada. No OpenTelemetry, acrescente a fonte e o medidor `Foundation.Messaging`.

No escopo de cada mensagem, `CurrentMessage.Value` diz qual está sendo tratada, para quem grava longe do handler (a auditoria da plataforma assina com o app que a publicou).

O handler responde `Done`, `Retry(motivo, espera?)` ou `Reject(motivo)`. Exceção conta como `Retry`. Esgotadas as tentativas, ou recusada, a mensagem vai para `foundation.dlq.<app>.<tipo>` com o motivo nos cabeçalhos; se nem a fila de falhas aceitar, ela volta ao stream. Nada some.

### Publicar pela outbox

- A mensagem é gravada com a mudança que a originou (`AddToOutbox` antes do `SaveChanges`, mesma transação) e conferida contra o contrato ali mesmo: o erro aparece na operação que o causou.
- O despachante (`AddOutboxDispatcher<TContext>`) publica em ordem de gravação, com concessão no banco (várias instâncias não publicam a mesma) e espera crescente quando o barramento recusa; nada some. Publicada, a linha guarda o stream e a posição dela (`stream`, `sequence`) e fica `Messaging:Outbox:Retention` (7 dias) para investigação.
- A linha também guarda a empresa (`tenant_id`) e a entidade (`entity`, o `subject` do envelope): é o que uma tela de operação filtra.
- **Fato que só acontece uma vez por entidade** ("contato criado"): use `MessageIds.Stable(hora do fato, "<tipo>/<id>")` como id (`CloudEvent.Create(..., id: ...)`). Gravado de novo (republicação de quem já existia), sai com o mesmo id, e o barramento (janela de deduplicação) e a inbox de cada consumidor descartam a cópia.

### Ver o que passou

- `DeadLetterStore`: lista (mais recentes primeiro, numa janela de tempo), lê e apaga as mensagens da fila de falhas **do app**. Ler não consome. É o que uma tela de operação usa para mostrar o motivo e reprocessar.
- `BusInspector`: tamanho de um stream e a fila de um consumidor (pendentes, em processamento, reentregues), só leitura.
- A inbox guarda, além do id, o assunto, a origem, a hora do evento, a entidade e a correlação: dá para responder "o que este app recebeu sobre o contato X".
- `BusInspector.ConsumersAsync(stream)`: todos os consumidores de um stream, com os assuntos que assinam e o ponto de confirmação (`AckFloor`). Com a posição gravada na outbox, `consumer.StateOf(sequence)` responde se aquele consumidor já leu a mensagem (`Read`), está com ela (`InProgress`) ou ainda não recebeu (`Waiting`).
- `BusInspector.DeadLettersAsync(assuntos)`: quantas mensagens do app estão na fila de falhas de cada consumidor, por app e tipo (só conta; não lê corpo).

### Trace e métricas

O envelope leva o `traceparent` de quem gravou. O envio pela outbox (`send <tipo>`) entra **no mesmo trace** da requisição que gravou a mensagem, e o consumidor abre o dele ligado a esse (span link, como pedem as convenções de mensageria do OpenTelemetry). Spans e logs levam só id, tipo, assunto, entidade, empresa e consumidor; nunca dados da mensagem.

| Métrica (Prometheus) | Atributos | Para quê |
| --- | --- | --- |
| `foundation_messaging_outbox_recorded_total` | tipo | Gravadas na outbox |
| `foundation_messaging_published_total` | tipo, resultado (`published`, `duplicate`, `failed`, `invalid`) | Publicações e falhas |
| `foundation_messaging_outbox_publish_lag_seconds` | tipo | Da gravação à confirmação do barramento: o indicador do objetivo de publicação |
| `foundation_messaging_outbox_pending` / `_failing` | outbox, tipo | Esperando publicação / que já falharam |
| `foundation_messaging_outbox_oldest_age_seconds` | outbox, tipo | A mais antiga pendente: **o alerta que importa** (publicador travado ou NATS fora) |
| `foundation_messaging_consumer_pending` / `_ack_pending` / `_redelivered` | stream, consumidor | Quem lê o que o app publica, e com que atraso (com `AddBusMetrics()`) |
| `foundation_messaging_dead_letters` | app consumidor, tipo | Mensagens do app na fila de falhas de quem consome (com `AddBusMetrics()`) |
| `foundation_messaging_consumed_total`, `_process_duration_seconds`, `_end_to_end_duration_seconds`, `_dead_lettered_total` | consumidor, tipo | Do lado de quem consome |

Empresa não entra como atributo de métrica (cresce sem limite); está no span e no log. `AddBusMetrics()` vai num processo só (o worker), porque é leitura do barramento.

### Permissões no NATS

Cada app tem um usuário no NATS com as permissões de `nats/permissions.conf`, gerado do catálogo por `NatsPermissions`: publica só nos streams de que é dono (`foundation.sample.>` para o `sample`) e na própria fila de falhas, administra só os streams que cria, vê os consumidores dos próprios streams e consome **só pelos consumidores duráveis declarados** em `catalog.json` (`durableConsumers`), com o nome exato (o curinga do NATS vale só para um token inteiro). Consumidor novo = uma linha em `durableConsumers`, os testes reescrevem o arquivo, e `deploy/stack.sh` leva o arquivo ao servidor. `SecuredBusTests` prova num NATS de verdade (`nats/test-server.conf`) que cada app faz o que precisa e nada além.

## Mudar um contrato

- **Campo novo opcional, valor novo de enum, descrição:** muda o schema e o exemplo no lugar. Depois do merge e do deploy de quem publica, copie o schema para `published/`.
- **Qualquer outra coisa** (tirar campo, tornar obrigatório, mudar tipo, tirar valor de enum): é uma versão nova (`.v2.json`, tipo `...v2`), publicada em paralelo com a antiga até os consumidores migrarem.
- Mensagem nova: schema, exemplo, entrada no `catalog.json` (com `title`; app novo ganha nome em `apps`), constante em `MessageTypes` e record em C#.

### Comandos (um app pede a outro)

- `kind: "command"`, tipo `foundation.<domínio>.cmd.<ação>.v<N>`, num stream de fila de trabalho (`retention: workqueue`) do app que executa (`owner`, que também é o único em `consumers`).
- `senders` lista os apps que podem pedir. O assunto termina em `{app}` (`foundation.worker.cmd.report.generate.v1.sample`), e cada app só tem permissão de publicar no assunto com o próprio nome: quem executa sabe quem pediu pelo assunto, sem confiar no corpo.
- O stream é criado por quem executa: até ele subir, a outbox de quem pede segura o comando e tenta de novo.
- A validade do comando vai no envelope (`expiresat`); vencido, ele vai para a fila de falhas em vez de executar.

### Fatos compartilhados: referências entre apps (`foundation.refs`)

Alguns fatos são contados por vários apps no mesmo formato. Exemplo: "este registro, que outros apps citam, mudou". Eles funcionam assim:

- O stream é da plataforma (`REFS`; todo app o garante na subida).
- No catálogo, `owner` é `platform` e `senders` lista quem pode contar.
- O assunto termina em `{app}`, como nos comandos. Cada app publica só no próprio (`foundation.refs.entity.changed.v1.sample`), e quem consome sabe a origem pelo assunto.

`foundation.refs.entity.changed.v1` leva o resumo do registro: `ref`, título, subtítulo, situação, caminho no app e `version`. `foundation.refs.entity.deleted.v1` avisa que o registro foi apagado.

A referência é `<app>/<tipo>/<id>` (`EntityRef` em C#). A empresa vai no envelope, em `orgid`: a organização do provedor de identidade, com o mesmo id em todos os apps. Quem guarda o resumo ignora um `version` menor que o que já tem.
