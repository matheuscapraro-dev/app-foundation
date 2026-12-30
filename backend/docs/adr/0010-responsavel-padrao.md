# ADR 0010: responsável padrão, repassar e pegar

- Data: 2026-11-18
- Situação: aceita

## Contexto

Nos apps, o que chega sozinho (um pedido vindo de outro app, a conversa nova de um canal, um
pedido para o planejamento) entra sem responsável ou fica com quem pediu. A empresa quer dizer, para cada
porta de entrada, quem recebe por padrão (todo pedido vai para uma pessoa), e que essa pessoa
possa repassar o registro, ou outra pessoa possa pegá-lo, com os mesmos avisos em todos os apps.

## Decisão

- **Porta de entrada é do app.** O app declara as portas (`AssignmentEntryPoint`: id gravado, nome, frase,
  permissão de quem pode receber e, se houver, o nome do recorte). Recortes (um canal, um funil) vêm de um
  `IAssignmentScopeSource` do app.
- **Uma regra por porta e recorte** (`assignment_rules`, única por empresa, porta e recorte): a pessoa que
  recebe. Sem regra, o registro fica sem responsável, na fila, como antes. Rodízio e ausência ficam para
  depois; a tabela aceita ganhar o modo sem quebrar.
- **Quem recebe é escolhido na criação.** `AssignmentRouter.ResolveAsync(porta, recorte)` devolve a pessoa
  do recorte, senão a da porta toda, senão nulo. Só vale membro ativo cujo papel tem a permissão da porta;
  regra com quem não pode mais receber é pulada. Quem sai da empresa tem as regras apagadas
  (`IMemberRemovalHook`).
- **Repassar e pegar são rotas do app**, que sabe quem pode mexer no registro e grava o histórico dele. A
  plataforma dá a conferência (`AssignmentRouter.IsEligibleAsync`) e os avisos (`AssignmentNotices`): quem
  recebe é avisado (menos quando pegou para si), quem perdeu é avisado (menos quando foi ele que repassou) e o
  aviso não lido de quem perdeu sai. Pegar o que já tem dono é permitido; o dono antigo recebe o aviso.
- **A visibilidade não muda.** A regra só escolhe o responsável; quem via o registro continua vendo.
- **Configuração em cada app** (`/assignment-rules`, com a permissão de gerenciar do app). Uma tela única
  na Central fica para depois.

## Consequências

- Cada app gera a migration da tabela e registra os dois tipos de aviso dele ("chegou para você" e "saiu de
  você") com o renderizador.
- O componente de tela (seletor da regra, botões de repassar e pegar) nasce no primeiro app e vai para o
  `frontend/packages/app-shell` quando o segundo app usar.
