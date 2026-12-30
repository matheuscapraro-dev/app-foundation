# Arquitetura

```mermaid
flowchart LR
  N[Navegador] -- cookie de sessão --> P[Proxy HTTPS]
  G[Agente] -- token --> P
  P --> W1[web] & A1[app A: API]
  A1 --- D1[(banco A)]
  K1[app A: worker] --- D1
  A1 -- OIDC --> E[Microsoft Entra ID]
  K1 -- outbox --> B{{NATS JetStream}}
  B --> K2[app B: worker]
  K2 --- D2[(banco B)]
  A1 -- HTTP autenticado --> A2[app B: API]
  A2 --- D2
```

## Serviços

Cada app é um serviço: domínio, banco, API, worker, front e deploy próprios. Um app não lê o banco do outro nem referencia o
código dele. A API responde às pessoas; o worker entrega eventos, consome o barramento, manda e-mail e faz a manutenção.

Comece com poucos apps. Separe quando o assunto tem dono, dados e ritmo próprios, não por tamanho: um módulo dentro de um app custa
bem menos que um serviço novo.

## Como os apps conversam

| Preciso de | Uso | Se o outro estiver fora |
| --- | --- | --- |
| Contar que algo aconteceu | Fato no barramento | Espera no stream |
| Pedir um trabalho | Comando no barramento | Espera na fila |
| Uma resposta agora | HTTP com `Foundation.ServiceAuth` | A tela mostra o erro e segue sem aquele dado |

O dono do dado é um app só. Quem precisa de uma cópia guarda o que os eventos contam e aceita que ela chegue um pouco depois.
O detalhe está em [backend/docs/mensageria.md](../backend/docs/mensageria.md).

## Login

A API conduz o OIDC e guarda a sessão num cookie; o front não vê token. O provedor é configuração (`Auth:CentralProvider` e
`Auth:Providers:<chave>`): o modelo vem com `microsoft`, e qualquer outro provedor OIDC entra do mesmo jeito.

O Microsoft Entra ID não manda `email_verified`. Por isso o app liga `TrustEmail`, que só vale com o id de um diretório na
`Authority`. As chamadas entre apps pedem um token de máquina (`client_credentials`); para usá-las com o Entra, registre a API de
cada app e configure `ServiceAuth` com o escopo `api://<app>/.default`.

## Dentro de um app

A anatomia das camadas, do front e a receita de um módulo novo estão no `docs/arquitetura.md` de cada app (origem:
[template/docs/arquitetura.md](../template/docs/arquitetura.md)). As decisões da base estão em
[backend/docs/adr](../backend/docs/adr).
