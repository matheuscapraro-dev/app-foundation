# ADR 0013: busca de registros entre os apps, perguntando a cada um na hora

- Situação: aceita
- Data: 2026-12-27

## Contexto

A paleta de cada app acha os registros dele. Quem procura o código de um negócio muitas vezes não sabe em que app ele está agora: a oportunidade, a cotação, o pedido e a ordem de compra levam o mesmo código e moram em apps diferentes. As fontes da busca estavam escritas no front de cada app, então outro app não tinha como usá-las.

## Decisão

- **O app descreve cada tipo uma vez, no servidor** (`IRecordSource`): a permissão da tela, a consulta da tela e o que mostrar. A mesma fonte serve à paleta do app e à dos outros.
- **Pergunta na hora, sem índice central.** O app chama os outros pelas chamadas entre apps (`/api/svc/v1/records/search`), em nome de quem está logado. Quem decide o que a pessoa vê é o app chamado, com o papel dela lá: nenhuma permissão é copiada.
- **Uma chamada por app, com prazo de 4 segundos.** O app lento não segura os outros. Fora do ar, sem busca ou sem acesso não é erro: a resposta diz `available: false`, e a tela segue sem ele.
- **A lista de apps vem da infra** (`ServiceAuth:Services`): app novo entra na busca sem mudar código nos que já existem.

## Alternativas

- **Índice central alimentado pelo barramento** (como a caixa única de avisos): responde numa consulta só, mas copia nomes de clientes e valores para fora do app dono e precisa refazer lá a permissão de cada um. Fica para quando a pergunta na hora pesar.
- **O navegador chamando cada app direto**: pediria CORS e sessão em cada domínio.

## Consequências

- Cada busca vira uma consulta curta em cada app que a pessoa usa. As fontes têm de responder com índice e limite pequeno.
- Para responder, o app precisa aceitar chamadas de outros (`AddFoundationServiceAuthentication`).
