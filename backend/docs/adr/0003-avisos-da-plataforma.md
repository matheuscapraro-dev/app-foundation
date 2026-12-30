# ADR 0003: avisos da plataforma, com tipos registrados por app e alvo por referência

- Data: 2026-10-24
- Situação: aceita

## Contexto

Todo app precisa avisar as pessoas: no app, por e-mail, com preferências, o sino e a central. Feito em cada app, o aviso
ganha uma chave estrangeira para cada coisa que pode apontar, os tipos viram enums do app, e os textos e links ficam num
`switch` repetido no backend e no front. Além disso, queremos que:

- os motivos se somam: se a pessoa é a responsável e também foi mencionada, o aviso é um só, do tipo mais forte, e herda o e-mail;
- avisos do mesmo alvo se juntam ("3 comentários novos em T-123");
- marcar como lidos de uma vez todos os avisos de um alvo, cancelando o e-mail pendente.

## Decisão

Pacotes `Foundation.Notifications` (núcleo, sem ASP.NET, para o worker) e `Foundation.Notifications.AspNetCore` (as rotas). Na casca, `@foundation/app-shell/notifications/*`.

- **Alvo por referência.** O aviso aponta para `Target`, uma referência em texto no formato `<app>/<tipo>/<id>` (o `EntityRef` dos contratos), mais uma `Anchor` opcional (o comentário dentro da tarefa, para o link abrir rolado até ele). Sem chave estrangeira: quando o alvo some, o app chama `RemoveForTargetAsync`.
- **Tipos registrados pelo app.** Cada app registra os tipos dele (`AddNotificationKind`). Cada tipo tem:
  - um tópico (agrupa na tela e nas preferências);
  - uma prioridade (o mais forte vence quando os motivos se somam);
  - os canais padrão (e-mail);
  - a espera antes do e-mail (só sai se o aviso continuar não lido).
- **Texto e link no servidor.** O app implementa `INotificationRenderer`: dado o aviso, devolve título, corpo e caminho. A API entrega o aviso já escrito, e o mesmo texto vai para o e-mail. O front não precisa de um `switch` por tipo.
- **Um aviso por alvo, enquanto não lido.** Notificar a mesma pessoa sobre um alvo com aviso não lido junta no mesmo aviso:
  - a contagem sobe;
  - o tipo passa a ser o mais forte;
  - o e-mail pendente continua, ou passa a existir, se o tipo novo pede e-mail.

  Ler o aviso (ou marcar o alvo como lido) cancela o e-mail que ainda não saiu.
- **Regras na plataforma, não em cada handler.**
  - Quem fez a ação nunca recebe.
  - Quem não é mais membro ativo da empresa não recebe.
  - A preferência da pessoa por tópico e canal vale por cima do padrão do tipo.
- **Entrega.**
  - No app: na hora, pelo stream (`notification.created`, `notifications.changed`), com o `Foundation.Realtime`.
  - E-mail: uma varredura no worker, em lote por pessoa (um ou um resumo), com `FOR UPDATE SKIP LOCKED` para várias instâncias.
- **Destinatário** é o `User.Id` do app. Entre apps, o `sub` do provedor de identidade.

## Consequências

- O app gera a migration das tabelas (`notifications`, `notification_preferences`).
- Fica para depois:
  - uma caixa única de avisos de todos os apps, alimentada por eventos;
  - o resumo diário por e-mail.

  A API já não fecha a porta para nenhum dos dois: o alvo diz de que app é o aviso, e o canal de e-mail é um entre outros.
