#!/usr/bin/env bash
set -euo pipefail
umask 077
cd "$(dirname "$0")"
if [[ -x "$HOME/.local/share/casalili-sdk/dotnet" ]]; then
  export DOTNET_ROOT="$HOME/.local/share/casalili-sdk"
  export PATH="$DOTNET_ROOT:$PATH"
fi
export LILI_DATA="${LILI_DATA:-$HOME/.local/share/casalili-datos}"
dotnet build -c Release --nologo
app=(dotnet bin/Release/net10.0/CasaLili.dll)
if [[ ! -f "$LILI_DATA/.iniciado" ]]; then
  echo "Configure la cuenta admin de este equipo"
  "${app[@]}" user admin admin
  touch "$LILI_DATA/.iniciado"
fi
echo "Abra http://127.0.0.1:${LILI_PORT:-8092}/"
exec "${app[@]}"
