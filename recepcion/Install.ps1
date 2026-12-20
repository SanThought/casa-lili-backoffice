#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
$dest = Join-Path $env:ProgramFiles 'CasaLili'
$exe = Join-Path $dest 'CasaLili.exe'
$root = Join-Path $dest 'var'
if (Get-Service CasaLili -ErrorAction SilentlyContinue) { throw "El servicio ya existe. Revise LEEME antes de actualizar." }
if (Test-Path $dest) { throw "Ya existe la carpeta CasaLili. No se sobrescribieron archivos." }
if (-not (Test-Path (Join-Path $PSScriptRoot 'app\CasaLili.exe'))) { throw 'Extraiga el paquete completo antes de instalar.' }
New-Item $dest -ItemType Directory | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'app\*') -Destination $dest -Recurse
New-Item $root -ItemType Directory | Out-Null
& icacls.exe $root /inheritance:r /grant:r '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' '*S-1-5-19:(OI)(CI)M'
if ($LASTEXITCODE) { throw "No se pudo restringir el acceso a los datos." }
$env:LILI_DATA=$root
Write-Host 'Cree una clave personal para admin (12 caracteres o mas).'
& $exe user admin admin
if ($LASTEXITCODE) { throw 'No se pudo crear admin.' }
Write-Host 'Cree una clave diferente para recepcion.'
& $exe user recepcion desk
if ($LASTEXITCODE) { throw 'No se pudo crear recepcion.' }
$cmd = '"' + $exe + '"'
New-Service -Name 'CasaLili' -BinaryPathName $cmd -StartupType Automatic | Out-Null
& sc.exe config CasaLili obj= 'NT AUTHORITY\LocalService'
if ($LASTEXITCODE) { Set-Service CasaLili -StartupType Disabled; throw 'Revise la cuenta del servicio.' }
& sc.exe failure CasaLili reset= 86400 actions= restart/10000/restart/30000/restart/60000
Start-Service CasaLili
$shortcut=Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) 'Casa Lili.url'
Set-Content $shortcut "[InternetShortcut]`r`nURL=http://127.0.0.1:8092/" -Encoding ASCII
Write-Host 'Abra Casa Lili en el escritorio. Guarde una copia externa de la clave var\recovery.key.'
