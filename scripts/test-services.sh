#!/usr/bin/env bash
# Os servidores de que as provas precisam, na máquina, sem Docker. Sobrevivem entre rodadas, em
# ~/.app-foundation/services; cada prova cria e apaga o próprio banco.
#
# Uso:
#   eval "$(scripts/test-services.sh postgres nats nats-secured s3)"   sobe o que faltar e exporta
#   scripts/test-services.sh --stop                                    desliga todos
#
# Exporta (variável já definida vence, e o servidor não é subido):
#   postgres      FOUNDATION_TEST_DATABASE
#   nats          FOUNDATION_TEST_NATS_URL
#   nats-secured  FOUNDATION_TEST_NATS_SECURED_URL
#   s3            FOUNDATION_TEST_S3 (endpoint|chave|segredo, RustFS)
#
# Os binários vêm do PATH, de FOUNDATION_PG_BIN (o pg_ctl), FOUNDATION_NATS_BIN e FOUNDATION_RUSTFS_BIN ou, no
# Windows, dos pacotes oficiais. As mensagens vão para a saída de erro: a saída padrão é o que o `eval` executa.
set -euo pipefail

STATE=${FOUNDATION_MANUAL_STATE:-$HOME/.app-foundation}
DIR=$STATE/services
PG_PORT=${FOUNDATION_TEST_PG_PORT:-54380}
NATS_PORT=${FOUNDATION_TEST_NATS_PORT:-4380}
NATS_SECURED_PORT=${FOUNDATION_TEST_NATS_SECURED_PORT:-4381}
S3_PORT=${FOUNDATION_TEST_S3_PORT:-9370}
PG_VERSION=17.6-1
NATS_VERSION=2.12.1
RUSTFS_VERSION=1.0.1
PG_USER=postgres
PG_PASSWORD=postgres
# As mesmas credenciais que as provas usam no contêiner.
S3_KEY=foundation-tests
S3_SECRET=foundation-tests-secret
ROOT=$(cd "$(dirname "$0")/.." && pwd)

die() { echo "erro: $*" >&2; exit 1; }
say() { echo "$*" >&2; }
windows() { [[ $(uname -s) == MINGW* || $(uname -s) == MSYS* ]]; }
listening() { (exec 3<>"/dev/tcp/127.0.0.1/$1") 2>/dev/null; }
# Caminho que os programas nativos do Windows entendem (C:/...); fora do Windows, o mesmo.
native() { if windows; then cygpath -m "$1"; else printf '%s' "$1"; fi; }

mkdir -p "$DIR"

# O primeiro executável que existir entre os candidatos.
first_executable() {
  local candidate
  for candidate in "$@"; do
    [[ -x $candidate ]] && { echo "$candidate"; return 0; }
  done
  return 1
}

stop_pid() {
  [[ -f $DIR/$1.pid ]] || return 0
  local pid
  pid=$(cat "$DIR/$1.pid")
  if windows; then taskkill //F //PID "$pid" >/dev/null 2>&1 || true; else kill "$pid" 2>/dev/null || true; fi
  rm -f "$DIR/$1.pid"
}

# Sobe um programa em segundo plano, guarda o pid e espera a porta abrir.
start_bg() {
  local name=$1 port=$2
  shift 2
  nohup "$@" </dev/null >"$DIR/$name.log" 2>&1 &
  local job=$!
  echo "$job" > "$DIR/$name.pid"
  for _ in $(seq 1 150); do
    if listening "$port"; then
      # No Git Bash, o taskkill precisa do pid do Windows, que só é o definitivo depois que o programa subiu.
      if windows; then cat "/proc/$job/winpid" > "$DIR/$name.pid"; fi
      return 0
    fi
    sleep 0.2
  done
  die "$name não subiu: veja $DIR/$name.log"
}

fetch_zip() {
  local url=$1 name=$2
  say "baixando $url"
  curl -fsSL --retry 3 -o "$DIR/$name.zip" "$url" || die "não consegui baixar $url"
  rm -rf "$DIR/$name.unzip" && mkdir "$DIR/$name.unzip"
  unzip -q "$DIR/$name.zip" -d "$DIR/$name.unzip" && rm -f "$DIR/$name.zip"
}

pg_bin() {
  local own=$DIR/pgsql/bin
  if [[ -n ${FOUNDATION_PG_BIN:-} ]]; then dirname "$FOUNDATION_PG_BIN"; return; fi
  if command -v pg_ctl >/dev/null && command -v initdb >/dev/null; then dirname "$(command -v pg_ctl)"; return; fi
  [[ -d $own ]] && { echo "$own"; return; }
  windows || die "não achei o Postgres: instale (apt install postgresql / brew install postgresql@17) ou defina FOUNDATION_PG_BIN"
  fetch_zip "https://get.enterprisedb.com/postgresql/postgresql-$PG_VERSION-windows-x64-binaries.zip" pg
  mv "$DIR/pg.unzip/pgsql" "$DIR/pgsql" && rm -rf "$DIR/pg.unzip"
  echo "$DIR/pgsql/bin"
}

nats_bin() {
  local own=$DIR/nats-server
  windows && own=$own.exe
  if [[ -n ${FOUNDATION_NATS_BIN:-} ]]; then echo "$FOUNDATION_NATS_BIN"; return; fi
  command -v nats-server >/dev/null && { command -v nats-server; return; }
  first_executable "$own" && return
  windows || die "não achei o nats-server: instale (brew install nats-server / pacote da distribuição) ou defina FOUNDATION_NATS_BIN"
  fetch_zip "https://github.com/nats-io/nats-server/releases/download/v$NATS_VERSION/nats-server-v$NATS_VERSION-windows-amd64.zip" nats
  mv "$DIR/nats.unzip/nats-server-v$NATS_VERSION-windows-amd64/nats-server.exe" "$own" && rm -rf "$DIR/nats.unzip"
  echo "$own"
}

rustfs_bin() {
  local own=$DIR/rustfs asset
  windows && own=$own.exe
  if [[ -n ${FOUNDATION_RUSTFS_BIN:-} ]]; then echo "$FOUNDATION_RUSTFS_BIN"; return; fi
  command -v rustfs >/dev/null && { command -v rustfs; return; }
  first_executable "$own" && return
  case $(uname -s)-$(uname -m) in
    MINGW*|MSYS*) asset=windows-x86_64 ;;
    Linux-x86_64) asset=linux-x86_64-musl ;;
    Linux-aarch64) asset=linux-aarch64-musl ;;
    Darwin-arm64) asset=macos-aarch64 ;;
    *) die "sem RustFS para $(uname -s) $(uname -m): instale e ponha no PATH" ;;
  esac
  fetch_zip "https://github.com/rustfs/rustfs/releases/download/$RUSTFS_VERSION/rustfs-$asset-v$RUSTFS_VERSION.zip" rustfs
  mv "$(find "$DIR/rustfs.unzip" -type f -name 'rustfs*' | head -1)" "$own" && rm -rf "$DIR/rustfs.unzip"
  chmod +x "$own"
  echo "$own"
}

start_postgres() {
  local pg
  pg=$(pg_bin)
  if ! listening "$PG_PORT"; then
    if [[ ! -f $DIR/pgdata/PG_VERSION ]]; then
      say "criando o banco das provas em $DIR/pgdata"
      printf '%s' "$PG_PASSWORD" > "$DIR/pgpass"
      "$pg/initdb" -D "$(native "$DIR/pgdata")" -U "$PG_USER" --pwfile="$(native "$DIR/pgpass")" \
        -A scram-sha-256 -E UTF8 --no-locale >"$DIR/initdb.log" 2>&1 || die "initdb falhou: veja $DIR/initdb.log"
      rm -f "$DIR/pgpass"
    fi
    say "subindo o Postgres das provas na porta $PG_PORT"
    # As provas criam um banco por execução e rodam em paralelo: folga de conexões. Dado descartável:
    # sem fsync.
    "$pg/pg_ctl" -D "$(native "$DIR/pgdata")" -l "$(native "$DIR/postgres.log")" -w \
      -o "-p $PG_PORT -c max_connections=300 -c fsync=off -c synchronous_commit=off -c full_page_writes=off" \
      start </dev/null >"$DIR/pg_ctl.log" 2>&1 || die "o Postgres não subiu: veja $DIR/postgres.log"
  fi
  echo "export FOUNDATION_TEST_DATABASE='Host=127.0.0.1;Port=$PG_PORT;Username=$PG_USER;Password=$PG_PASSWORD;Database=postgres'"
}

start_nats() {
  local nats
  nats=$(nats_bin)
  if ! listening "$NATS_PORT"; then
    say "subindo o NATS (JetStream) das provas na porta $NATS_PORT"
    mkdir -p "$DIR/jetstream"
    start_bg nats "$NATS_PORT" "$nats" -js -a 127.0.0.1 -p "$NATS_PORT" -sd "$(native "$DIR/jetstream")"
  fi
  echo "export FOUNDATION_TEST_NATS_URL='nats://127.0.0.1:$NATS_PORT'"
}

# O mesmo NATS com os usuários e as permissões geradas do catálogo (backend/nats), para as provas de permissão.
start_nats_secured() {
  local nats
  nats=$(nats_bin)
  if ! listening "$NATS_SECURED_PORT"; then
    say "subindo o NATS com permissões na porta $NATS_SECURED_PORT"
    mkdir -p "$DIR/jetstream-secured"
    start_bg nats-secured "$NATS_SECURED_PORT" "$nats" -js -a 127.0.0.1 -p "$NATS_SECURED_PORT" \
      -sd "$(native "$DIR/jetstream-secured")" -c "$(native "$ROOT/backend/nats/test-server.conf")"
  fi
  echo "export FOUNDATION_TEST_NATS_SECURED_URL='nats://127.0.0.1:$NATS_SECURED_PORT'"
}

start_s3() {
  local rustfs
  rustfs=$(rustfs_bin)
  if ! listening "$S3_PORT"; then
    say "subindo o RustFS (S3) das provas na porta $S3_PORT"
    mkdir -p "$DIR/s3data"
    start_bg rustfs "$S3_PORT" "$rustfs" server --address "127.0.0.1:$S3_PORT" \
      --access-key "$S3_KEY" --secret-key "$S3_SECRET" "$(native "$DIR/s3data")"
  fi
  echo "export FOUNDATION_TEST_S3='http://127.0.0.1:$S3_PORT|$S3_KEY|$S3_SECRET'"
}

if [[ ${1:-} == --stop ]]; then
  if [[ -f $DIR/pgdata/PG_VERSION ]]; then
    "$(pg_bin)/pg_ctl" -D "$(native "$DIR/pgdata")" stop -m fast >&2 || true
  fi
  for name in nats nats-secured rustfs; do stop_pid "$name"; done
  say "servidores das provas desligados"
  exit 0
fi

services=("$@")
(( ${#services[@]} > 0 )) || services=(postgres)
for service in "${services[@]}"; do
  case $service in
    postgres) [[ -n ${FOUNDATION_TEST_DATABASE:-} ]] || start_postgres ;;
    nats) [[ -n ${FOUNDATION_TEST_NATS_URL:-} ]] || start_nats ;;
    nats-secured) [[ -n ${FOUNDATION_TEST_NATS_SECURED_URL:-} ]] || start_nats_secured ;;
    s3) [[ -n ${FOUNDATION_TEST_S3:-} ]] || start_s3 ;;
    *) die "serviço desconhecido: $service (postgres, nats, nats-secured, s3)" ;;
  esac
done
