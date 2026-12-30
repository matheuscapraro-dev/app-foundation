#!/usr/bin/env bash
# Leva deploy/stack (proxy, Postgres e NATS) ao servidor e aplica.
#   deploy/stack.sh <usuario@servidor>
# Antes da primeira vez: Docker no servidor e /srv/foundation/stack/.env preenchido (modelo: .env.example).
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
host=${1:?uso: deploy/stack.sh <usuario@servidor>}
remote=/srv/foundation/stack

ssh "$host" "mkdir -p $remote/caddy/apps $remote/nats && test -f $remote/.env" \
  || { echo "erro: falta $remote/.env no servidor (modelo: deploy/stack/.env.example)" >&2; exit 1; }
scp -q deploy/stack/compose.yaml "$host:$remote/"
scp -q deploy/stack/caddy/Caddyfile "$host:$remote/caddy/"
scp -q deploy/stack/nats/nats.conf backend/nats/permissions.conf "$host:$remote/nats/"
ssh "$host" "cd $remote && docker compose up -d --wait && docker compose kill -s HUP nats"
