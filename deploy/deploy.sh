#!/usr/bin/env bash
# Publica um app: monta as imagens do commit, manda para o registro e troca a versão no servidor. O GitHub
# (.github/workflows/deploy.yml) e a máquina rodam este mesmo script.
#
#   deploy/deploy.sh <app> <usuario@servidor>              publica o commit atual, que precisa estar na main
#   deploy/deploy.sh <app> <usuario@servidor> --tag <sha>  volta para (ou repete) uma versão já publicada
#
# Precisa de Docker, pnpm e `docker login` no registro. REGISTRY: ghcr.io/<dono>/<repositório> (padrão: o origin).
# Se a versão nova não ficar saudável, o script volta sozinho para a anterior.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
die() { echo "erro: $*" >&2; exit 1; }
say() { printf '\n== %s\n' "$*"; }

app=${1:?uso: deploy/deploy.sh <app> <usuario@servidor> [--tag <sha>]}
host=${2:?diga o servidor (usuario@endereço)}
[[ $app =~ ^[a-z][a-z0-9]+$ ]] || die "id de app inválido: $app"
[[ -d apps/$app ]] || die "apps/$app não existe"

if [[ -z ${REGISTRY:-} ]]; then
  origin=$(git remote get-url origin)
  origin=${origin%.git}
  REGISTRY=ghcr.io/$(sed -E 's#^.*github\.com[:/]##' <<< "$origin")
fi
REGISTRY=$(tr '[:upper:]' '[:lower:]' <<< "$REGISTRY")

if [[ ${3:-} == --tag ]]; then
  tag=${4:?diga a versão}
  [[ $tag =~ ^[0-9a-f]{7,40}$ ]] || die "versão inválida: $tag"
else
  [[ -z $(git status --porcelain) ]] || die "há mudança sem commit: só se publica o que está no histórico"
  tag=$(git rev-parse HEAD)
  git fetch --quiet origin main
  git merge-base --is-ancestor "$tag" origin/main || die "o commit $tag não está na main"

  if docker manifest inspect "$REGISTRY/$app-web:$tag" >/dev/null 2>&1; then
    say "imagens de $tag já existem"
  else
    say "imagens de $tag"
    for target in api worker; do
      docker build -f "apps/$app/api/Dockerfile" --target "$target" --build-arg VERSION="$tag" -t "$REGISTRY/$app-$target:$tag" .
    done
    pnpm install --frozen-lockfile
    pnpm exec turbo build --filter="@$app/web"
    context=$(mktemp -d)
    trap 'rm -rf "$context"' EXIT
    deploy/web/prepare-context.sh "apps/$app/web/dist" "$context/web"
    docker build -t "$REGISTRY/$app-web:$tag" "$context/web"
    # O front por último: a imagem dele no registro diz que as três chegaram.
    for image in api worker web; do docker push "$REGISTRY/$app-$image:$tag"; done
  fi
fi

say "publicando $app em $host"
remote=/srv/foundation/apps/$app
# shellcheck disable=SC2029 # os valores são desta máquina, já validados
ssh "$host" "mkdir -p '$remote' && test -f '$remote/app.env'" \
  || die "falta $remote/app.env no servidor (modelo: deploy/app/app.env.example)"
scp -q deploy/app/compose.yaml "$host:$remote/compose.yaml"

# shellcheck disable=SC2087
ssh "$host" bash -s -- "$app" "$REGISTRY" "$tag" <<'REMOTE'
set -euo pipefail
app=$1 registry=$2 tag=$3
cd "/srv/foundation/apps/$app"
hostname=$(sed -n 's/^HOSTNAME_PUBLIC=//p' app.env)
[[ -n $hostname ]] || { echo "erro: HOSTNAME_PUBLIC vazio no app.env" >&2; exit 1; }

release() { printf 'APP=%s\nREGISTRY=%s\nTAG=%s\n' "$app" "$registry" "$1" > release.env; }
up() { docker compose --env-file release.env pull -q && docker compose --env-file release.env up -d --remove-orphans; }
healthy() {
  for _ in $(seq 60); do
    curl -fsS -m 3 --resolve "$hostname:443:127.0.0.1" "https://$hostname/health/ready" >/dev/null 2>&1 && return 0
    sleep 2
  done
  return 1
}

cat > "/srv/foundation/stack/caddy/apps/$app.caddy" <<CADDY
$hostname {
	encode zstd gzip
	@api path /api/* /mcp /mcp/* /health/* /.well-known/*
	handle @api {
		reverse_proxy $app-api:8080 {
			flush_interval -1
		}
	}
	handle {
		reverse_proxy $app-web:8080
	}
}
CADDY

previous=$(sed -n 's/^TAG=//p' release.env 2>/dev/null || true)
release "$tag"
if up && docker compose -f /srv/foundation/stack/compose.yaml exec -T proxy caddy reload --config /etc/caddy/Caddyfile && healthy; then
  echo "no ar: $tag"
  exit 0
fi
docker compose --env-file release.env logs --tail 40 api >&2 || true
if [[ -n $previous && $previous != "$tag" ]]; then
  echo "a versão nova não ficou saudável: voltando para $previous" >&2
  release "$previous"
  up
fi
exit 1
REMOTE
