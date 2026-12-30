# ADR 0004: arquivos e notas da plataforma

- Data: 2026-10-25
- Situação: aceita

## Contexto

Arquivos e notas aparecem em quase todo app, e são fáceis de fazer pela metade. O que se espera deles:

- o arquivo enviado pela tela sobe direto ao storage, com link assinado, e só fica disponível depois de conferido pelos bytes (um executável renomeado para `.pdf` é recusado);
- cada uso tem as suas regras (tipos e tamanho), e a empresa tem uma cota;
- a limpeza apaga o envio abandonado e o arquivo que chegou mas ninguém usou;
- a nota tem menções no formato `<@id>`, que viram aviso, com recibo de leitura para quem escreveu, e leva arquivos.

Nada disso depende do que o app faz: só muda o registro a que a nota ou o arquivo pertence.

## Decisão

Três pacotes novos. Na casca, `@foundation/app-shell/files/*` e `@foundation/app-shell/notes/*`.

### `Foundation.Files` (núcleo, sem ASP.NET)

- **O registro do arquivo** (`StoredFile`, tabela `stored_files`) levanta os eventos `file.available` e `file.deleted`.
- **As regras por uso** (`FilePolicy`) são do módulo que usa. Os usos enviados pela tela são registrados (`AddFilePolicy`), para a limpeza saber o que pode apagar.
- **A chave no storage** é montada por um `IFileKeyLayout`. O padrão separa por empresa e uso; o app que organiza o bucket por pasta troca pelo dele.
- **Quem usa um arquivo** é dito por quem guarda o id (`IStoredFileUsage`): a limpeza só apaga o arquivo que nenhum uso devolve.
- **As rotas ficam com o módulo dono.** Quem pode enviar e baixar depende do registro a que o arquivo está ligado, e só o módulo sabe. O pacote não tem `AspNetCore`.

### `Foundation.Notes` e `Foundation.Notes.AspNetCore`

- **Alvo por referência.** A nota aponta para `Target`, no formato `<app>/<tipo>/<id>`, como os avisos (ADR 0003). Sem chave estrangeira para o registro.
- **A permissão é do app.** O app implementa `INoteTargets`:
  - o que quem está logado pode fazer nas notas de um alvo (nada, ler ou escrever);
  - o nome e o caminho do alvo, para o aviso.

  Corrigir e apagar continuam só de quem escreveu; fixar no topo é de quem lê.
- **Menção é aviso.** O tipo `note.mention` (tópico `mention`, com recibo) é registrado pelo pacote, que também escreve o texto ("Ana mencionou você em a tarefa X", com o começo da nota). Para isso, os avisos passam a aceitar mais de um `INotificationRenderer`: cada aviso fica com o texto do primeiro que souber escrevê-lo. O alvo do aviso é a nota (`<app>/note/<id>`), para o recibo ser por nota.
- **Os arquivos da nota** são do uso `note.attachment` e ficam na tabela `note_attachments`. Saem com a nota, ou quando a correção os tira.
- **As telas abertas** recebem `notes.changed` com o alvo e releem a lista.

## Consequências

- O app gera a migration das tabelas (`stored_files`, `notes`, `note_attachments`).
- Fica para depois:
  - a biblioteca de arquivos da empresa;
  - os ZIPs para baixar várias coisas de uma vez;
  - comentários em cadeia (respostas a uma nota).
