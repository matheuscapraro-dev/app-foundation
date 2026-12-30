#!/usr/bin/env bash
# As provas do repositório. O GitHub (.github/workflows/ci.yml) e a máquina rodam este mesmo script.
#
#   scripts/check.sh                 tudo: backend, frontend, modelo e cada app de apps/
#   scripts/check.sh backend         build e provas de Foundation.*
#   scripts/check.sh frontend        build, tipos, lint, provas e formatação dos pacotes @foundation/*
#   scripts/check.sh template        gera um app com outro nome e roda nele as provas de um app
#   scripts/check.sh app <id>        provas de um app
#
# Os serviços das provas (Postgres, NATS, S3) sobem por scripts/test-services.sh, que os deixa no ar para a
# próxima rodada; `scripts/test-services.sh --stop` desliga. Variável FOUNDATION_TEST_* já definida vence.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
root=$PWD
export VITEST_MAX_WORKERS=${VITEST_MAX_WORKERS:-2}
threads=${FOUNDATION_TEST_THREADS:-2}
modules=${FOUNDATION_TEST_MODULES:-3}
configuration=${CONFIGURATION:-Release}

die() { echo "erro: $*" >&2; exit 1; }
say() { printf '\n== %s\n' "$*"; }

services() {
  local exports
  exports=$(scripts/test-services.sh "$@")
  eval "$exports"
}

# O arquivo gerado tem que ser o commitado: a pessoa que muda a origem regenera no mesmo PR.
unchanged() {
  local before=$1 path=$2
  [[ $before == "$(fingerprint "$path")" ]] || die "$path estava defasado: o build o regenerou, commite a versão nova"
}
fingerprint() { find "$1" -type f -print0 | sort -z | xargs -0 cat | git hash-object --stdin; }

backend() {
  say "backend: build"
  dotnet build backend/Foundation.slnx -c "$configuration" -nologo
  services postgres nats nats-secured s3
  say "backend: provas"
  local before
  before=$(fingerprint backend/nats)
  dotnet test --solution backend/Foundation.slnx --no-build -c "$configuration" --max-parallel-test-modules "$modules" -- --max-threads "$threads"
  unchanged "$before" backend/nats
}

install() { pnpm install --frozen-lockfile; }

frontend() {
  install
  say "frontend: pacotes"
  pnpm exec turbo build typecheck lint test --filter='./frontend/packages/*' --concurrency=2
  pnpm format:check
}

app() {
  local id=$1 dir=apps/$1 before
  [[ -d $dir ]] || die "apps/$id não existe"
  say "$id: backend"
  before=$(fingerprint "$dir/api/openapi")
  (cd "$dir/api" && dotnet build -c "$configuration" -nologo)
  unchanged "$before" "$dir/api/openapi"
  services postgres
  (cd "$dir/api" && dotnet test --no-build -c "$configuration" --max-parallel-test-modules 2 -- --max-threads "$threads")

  say "$id: cliente da API e front"
  before=$(fingerprint "$dir/api-client/src/generated")
  pnpm --filter "@$id/api-client" generate
  unchanged "$before" "$dir/api-client/src/generated"
  pnpm exec turbo build typecheck lint test size --filter="@$id/web" --filter="@$id/api-client" --concurrency=2
}

# O modelo é provado gerando um app com nome e portas diferentes, para pegar o que ficou escrito.
template() {
  local id=modelcheck
  [[ ! -e apps/$id ]] || die "apps/$id já existe (sobra de uma rodada anterior?): confira e apague"
  cp pnpm-lock.yaml "$root/.turbo-lock.bak"
  # shellcheck disable=SC2064
  trap "rm -rf '$root/apps/$id'; mv -f '$root/.turbo-lock.bak' '$root/pnpm-lock.yaml'" EXIT
  say "modelo: gerando apps/$id"
  node scripts/new-app.mjs "$id" --name ModelCheck --description "Prova do modelo." --port 5890
  if grep -rIliE 'templateapp' "apps/$id"; then die "o nome do modelo ficou escrito nos arquivos acima"; fi
  pnpm install --no-frozen-lockfile
  pnpm exec prettier --write --log-level warn "apps/$id"
  app "$id"
}

all() {
  backend
  frontend
  for dir in apps/*/; do
    [[ -d ${dir}api ]] && app "$(basename "$dir")"
  done
  template
}

case ${1:-all} in
  backend | frontend | template | all) "${1:-all}" ;;
  app) install; app "${2:?diga o id do app}" ;;
  *) die "uso: scripts/check.sh [backend|frontend|template|app <id>]" ;;
esac
say "verde"
