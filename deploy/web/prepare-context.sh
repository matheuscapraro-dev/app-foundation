#!/usr/bin/env bash
# Monta o contexto da imagem do front: o build (dist/), a configuração do nginx e os cabeçalhos de
# segurança. Os cabeçalhos têm uma fonte só, o vite.config.ts, que os escreve em dist/_headers (formato
# Cloudflare/Netlify); aqui eles viram `add_header` do nginx.
#
#   deploy/web/prepare-context.sh <pasta-dist> <pasta-de-saída>
set -euo pipefail

dist=${1:?pasta do build}
out=${2:?pasta de saída}
here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)

[[ -f $dist/index.html ]] || { echo "build não encontrado em $dist" >&2; exit 1; }
rm -rf "$out"
mkdir -p "$out"
cp -r "$dist" "$out/dist"
cp "$here/Dockerfile" "$here/nginx.conf" "$out/"

headers=$out/security-headers.conf
: > "$headers"
if [[ -f $dist/_headers ]]; then
  # Linhas "  Nome: valor" do bloco "/*".
  while IFS= read -r line; do
    [[ $line =~ ^[[:space:]]+([A-Za-z-]+):[[:space:]]*(.+)$ ]] || continue
    name=${BASH_REMATCH[1]}
    value=${BASH_REMATCH[2]//\"/\\\"}
    printf 'add_header %s "%s" always;\n' "$name" "$value" >> "$headers"
  done < "$dist/_headers"
  rm -f "$out/dist/_headers"
fi
echo "contexto do front em $out ($(wc -l < "$headers") cabeçalhos)"
