# Operação

## Caminho de uma mudança

1. PR: o CI roda `scripts/check.sh` por partes e procura segredos no histórico. App novo entra na lista `part` de
   `.github/workflows/ci.yml` como `app <id>`.
2. Merge na `main`.
3. Publicar: Actions, workflow **Deploy**, ou `deploy/deploy.sh <app> <usuario@servidor>` na máquina. É o mesmo script: monta as imagens
   do commit, manda para o `ghcr.io`, troca a versão e espera `/health/ready`. Se não ficar saudável, volta para a anterior.

Sem o GitHub Actions, `scripts/check.sh` e `deploy/deploy.sh` na máquina fazem o caminho inteiro.

**Rollback:** `deploy/deploy.sh <app> <usuario@servidor> --tag <sha anterior>`. As migrations não voltam: por isso, mudança que quebra a versão
anterior vai em duas entregas.

## Preparar um servidor

Precisa de Docker com o plugin compose, `curl`, um usuário com acesso ao Docker e as portas 80 e 443 abertas.

1. Crie `/srv/foundation/stack/.env` a partir de `deploy/stack/.env.example` e proteja com `chmod 600`.
2. `deploy/stack.sh <usuario@servidor>` sobe o proxy, o Postgres e o NATS.
3. No servidor, `docker login ghcr.io` com um token que só lê pacotes.

## Publicar um app pela primeira vez

1. Crie o banco e o usuário:
   `docker compose exec postgres psql -U postgres -c "create role pedidos login password '...'" -c "create database pedidos owner pedidos"`, em
   `/srv/foundation/stack`.
2. Escreva `/srv/foundation/apps/<id>/app.env` a partir de `deploy/app/app.env.example`, com `chmod 600`.
3. No Microsoft Entra ID, inclua o redirect URI `https://<endereço>/api/v1/auth/external/microsoft/callback`.
4. Aponte o DNS para o servidor e rode o deploy.

## Backup

O repositório não traz backup. Antes do primeiro dado real, agende `pg_dump` de cada banco para fora do servidor e teste a restauração.
