#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
out="$PWD/artifacts"
mkdir -p "$out"
build=$(mktemp -d "$out/build-XXXXXX")
dotnet publish -c Release --self-contained -r win-x64 -o "$build" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
python3 - "$build" <<'PY'
import pathlib,sys,zipfile,hashlib
base=pathlib.Path(sys.argv[1])
target=base.parent/'CasaLili-Windows-x64.zip'
with zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED,compresslevel=5) as z:
    for name in ['LEEME.md','Install.ps1','imap.example.json']:
        z.write(name)
    for name in ['CasaLili.exe','appsettings.json','CasaLili.staticwebassets.endpoints.json','wwwroot/desk.css','wwwroot/desk.js','wwwroot/plantilla.csv']:
        z.write(base/name,'app/'+name)
with zipfile.ZipFile(target) as z:assert z.testzip() is None
print(target,hashlib.sha256(target.read_bytes()).hexdigest())
PY
