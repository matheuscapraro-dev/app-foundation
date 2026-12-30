# ADR 0001: base e apps no mesmo repositório, por referência direta

- Situação: aceita

## Contexto

A base (`Foundation.*` e `@foundation/*`) existe para não se repetir em cada app. Publicada em pacotes, cada melhoria pede
uma versão, uma credencial de registro e uma atualização por app. Isso só se paga com vários times ou repositórios.

## Decisão

Base e apps moram no mesmo repositório. No backend, `ProjectReference` (`$(FoundationSrc)`); no front, `workspace:*`. Uma mudança
na base e nos apps que ela afeta vai num PR só, e o CI prova tudo junto.

Cada app continua sendo um serviço à parte: banco, processos, imagens e deploy próprios. Um app nunca referencia outro app;
eles conversam pelo barramento ou por HTTP autenticado.

## Consequências

- Não há versão da base para acompanhar, nem token de registro para configurar.
- Mudança incompatível na base conserta os apps no mesmo PR.
- Se um dia a base precisar servir outros repositórios, os projetos já têm fronteiras (há prova de arquitetura) e podem virar
  pacotes sem mudar o código.
