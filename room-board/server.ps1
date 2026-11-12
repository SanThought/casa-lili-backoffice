# Casa Lili room board server. Windows PowerShell 5.1 or newer, nothing to install.
$ErrorActionPreference = 'Stop'
$Port = 8080
if ($env:HOTEL_PORT) { $Port = [int]$env:HOTEL_PORT }
$Root = $PSScriptRoot
$DataDir = Join-Path $Root 'data'
$StateFile = Join-Path $DataDir 'slots.json'
$LogFile = Join-Path $DataDir 'edit-log.jsonl'
$PwFile = Join-Path $DataDir 'password.txt'
$Utf8 = New-Object System.Text.UTF8Encoding($false)
if (-not (Test-Path $DataDir)) { New-Item -ItemType Directory -Path $DataDir | Out-Null }

$Defs = @(
  @(1, 'Suite', 'suite', '1 queen bed'),
  @(2, 'Mixed 1', 'mixed', '1 single + 1 double bed'),
  @(3, 'Mixed 2', 'mixed', '1 single + 1 double bed'),
  @(4, 'Double 1', 'double', '1 double bed'),
  @(5, 'Double 2', 'double', '1 double bed'),
  @(6, 'Double 3', 'double', '1 double bed'),
  @(7, 'Emergency 1', 'emergency', '1 double bed, only for emergencies'),
  @(8, 'Emergency 2', 'emergency', '1 double bed, only for emergencies')
)

function ToHex([byte[]]$b) { return ([BitConverter]::ToString($b)).Replace('-', '').ToLower() }
function FromHex([string]$s) {
  $b = New-Object byte[] ($s.Length / 2)
  for ($i = 0; $i -lt $b.Length; $i++) { $b[$i] = [Convert]::ToByte($s.Substring(2 * $i, 2), 16) }
  return ,$b
}
function Sha256Hex([string]$s) {
  $h = [System.Security.Cryptography.SHA256]::Create()
  return ToHex ($h.ComputeHash($Utf8.GetBytes($s)))
}
function Pbkdf2([string]$pw, [byte[]]$salt) {
  $d = New-Object System.Security.Cryptography.Rfc2898DeriveBytes($pw, $salt, 120000)
  return ,($d.GetBytes(32))
}
# Stored compact (not ISO) so ConvertFrom-Json never turns it into a DateTime. Bogota is always UTC-5.
function NowBogota { return [DateTimeOffset]::UtcNow.ToOffset([TimeSpan]::FromHours(-5)).ToString("yyyyMMdd'T'HHmmss") + '-05' }

# ---------- state ----------
function Load-State {
  if (-not (Test-Path $StateFile)) {
    $slots = @()
    foreach ($d in $Defs) { $slots += [pscustomobject]@{ id = $d[0]; label = $d[1]; kind = $d[2]; beds = $d[3]; guests = ''; price = $null } }
    Save-State $slots
    return $slots
  }
  return @((([IO.File]::ReadAllText($StateFile, $Utf8)) | ConvertFrom-Json).slots)
}
function Save-State($slots) {
  $json = ConvertTo-Json -InputObject ([pscustomobject]@{ slots = @($slots) }) -Depth 5
  $tmp = $StateFile + '.tmp'
  [IO.File]::WriteAllText($tmp, $json, $Utf8)
  Move-Item -Force -Path $tmp -Destination $StateFile
}
$script:Slots = Load-State

# ---------- log (append-only file, hash chained) ----------
function Entry-Hash($e) { return Sha256Hex (($e.t, $e.slot, $e.field, $e.old, $e.new, $e.prev) -join '|') }
$script:LastHash = ''
function Verify-Log {
  $prev = ''
  if (-not (Test-Path $LogFile)) { return $true }
  foreach ($line in [IO.File]::ReadAllLines($LogFile, $Utf8)) {
    if ($line.Trim() -eq '') { continue }
    $e = $line | ConvertFrom-Json
    if ($e.prev -ne $prev -or $e.h -ne (Entry-Hash $e)) { return $false }
    $prev = $e.h
  }
  $script:LastHash = $prev
  return $true
}
function Add-Log([string]$t, [string]$slot, [string]$field, [string]$old, [string]$new) {
  $e = [pscustomobject]@{ t = $t; slot = $slot; field = $field; old = $old; new = $new; prev = $script:LastHash }
  $e | Add-Member -NotePropertyName h -NotePropertyValue (Entry-Hash $e)
  [IO.File]::AppendAllText($LogFile, ((ConvertTo-Json -InputObject $e -Compress) + "`n"), $Utf8)
  $script:LastHash = $e.h
}
function Read-Log([int]$limit) {
  $items = @()
  if (Test-Path $LogFile) {
    $lines = [IO.File]::ReadAllLines($LogFile, $Utf8)
    for ($i = $lines.Length - 1; $i -ge 0 -and $items.Count -lt $limit; $i--) {
      if ($lines[$i].Trim() -eq '') { continue }
      $e = $lines[$i] | ConvertFrom-Json
      $items += [pscustomobject]@{ at = $e.t; slot = $e.slot; field = $e.field; old = [string]$e.old; new = [string]$e.new }
    }
  }
  return ConvertTo-Json -InputObject @($items) -Compress
}

# ---------- password and sessions ----------
$script:Sessions = @{}
$script:Fails = 0
$script:LockedUntil = [DateTime]::MinValue
function Pw-Configured { return (Test-Path $PwFile) }
function Set-Password([string]$pw) {
  $salt = New-Object byte[] 16
  [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($salt)
  [IO.File]::WriteAllText($PwFile, ((ToHex $salt) + ':' + (ToHex (Pbkdf2 $pw $salt))), $Utf8)
}
function Check-Password([string]$pw) {
  if (-not (Pw-Configured)) { return $false }
  $parts = ([IO.File]::ReadAllText($PwFile, $Utf8)).Trim().Split(':')
  $want = FromHex $parts[1]
  $got = Pbkdf2 $pw (FromHex $parts[0])
  $diff = 0
  for ($i = 0; $i -lt 32; $i++) { $diff = $diff -bor ($want[$i] -bxor $got[$i]) }
  return ($diff -eq 0)
}
function New-Session($res) {
  $r = New-Object byte[] 32
  [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($r)
  $tok = ToHex $r
  $script:Sessions[$tok] = [DateTime]::UtcNow.AddHours(12)
  $res.Headers.Add('Set-Cookie', "sid=$tok; Path=/; Max-Age=43200; HttpOnly; SameSite=Strict")
}
function Get-Session($req) {
  $c = $req.Headers['Cookie']
  if (-not $c) { return $null }
  foreach ($p in $c.Split(';')) {
    $p = $p.Trim()
    if ($p.StartsWith('sid=')) {
      $tok = $p.Substring(4)
      if ($script:Sessions.ContainsKey($tok) -and $script:Sessions[$tok] -gt [DateTime]::UtcNow) { return $tok }
      $script:Sessions.Remove($tok)
    }
  }
  return $null
}

# ---------- http helpers ----------
function Send($ctx, [int]$code, [string]$type, [string]$body) {
  $b = $Utf8.GetBytes($body)
  $ctx.Response.StatusCode = $code
  $ctx.Response.ContentType = "$type; charset=utf-8"
  $ctx.Response.Headers.Add('Cache-Control', 'no-store')
  $ctx.Response.ContentLength64 = $b.Length
  $ctx.Response.OutputStream.Write($b, 0, $b.Length)
  $ctx.Response.OutputStream.Close()
}
function Json($ctx, [int]$code, [string]$body) { Send $ctx $code 'application/json' $body }
function Err($ctx, [int]$code, [string]$msg) { Json $ctx $code (ConvertTo-Json -InputObject @{ error = $msg } -Compress) }
function Read-Form($req) {
  $sr = New-Object System.IO.StreamReader($req.InputStream, $Utf8)
  $txt = $sr.ReadToEnd()
  $f = @{}
  if ($txt.Length -gt 20000) { return $f }
  foreach ($kv in $txt.Split('&')) {
    if ($kv -eq '') { continue }
    $i = $kv.IndexOf('=')
    if ($i -lt 0) { $k = $kv; $v = '' } else { $k = $kv.Substring(0, $i); $v = $kv.Substring($i + 1) }
    $f[[uri]::UnescapeDataString($k.Replace('+', ' '))] = [uri]::UnescapeDataString($v.Replace('+', ' '))
  }
  return $f
}
function Slots-Json { return ConvertTo-Json -InputObject @($script:Slots | ForEach-Object { [pscustomobject]@{ id = $_.id; label = $_.label; kind = $_.kind; beds = $_.beds; guests = [string]$_.guests; price = $_.price; updatedAt = $_.updatedAt } }) -Compress }

function Edit-Slot($ctx, [string]$idStr, $f) {
  $id = 0
  if (-not [int]::TryParse($idStr, [ref]$id)) { Err $ctx 404 'no such slot'; return }
  $slot = $script:Slots | Where-Object { $_.id -eq $id } | Select-Object -First 1
  if (-not $slot) { Err $ctx 404 'no such slot'; return }
  $guests = ''
  if ($f.ContainsKey('guests')) { $guests = $f['guests'].Trim() }
  $raw = ''
  if ($f.ContainsKey('price')) { $raw = ($f['price'] -replace '[.,$\s]', '') }
  if ($guests.Length -gt 300) { Err $ctx 400 'guest names too long (max 300)'; return }
  $price = $null
  if ($raw -ne '') {
    if ($raw -notmatch '^\d{1,9}$') { Err $ctx 400 'price must be a whole number of pesos'; return }
    $price = [long]$raw
  }
  $oldG = [string]$slot.guests
  $oldP = $null
  if ($slot.price -ne $null) { $oldP = [long]$slot.price }
  $now = NowBogota
  $gCh = ($oldG -ne $guests)
  $pCh = ($oldP -ne $price)
  if ($gCh -or $pCh) {
    # log first: a change must never exist without its log row
    if ($gCh) { Add-Log $now $slot.label 'guests' $oldG $guests }
    if ($pCh) {
      $os = ''; if ($oldP -ne $null) { $os = [string]$oldP }
      $ns = ''; if ($price -ne $null) { $ns = [string]$price }
      Add-Log $now $slot.label 'price' $os $ns
    }
    $slot.guests = $guests
    $slot.price = $price
    if ($slot.PSObject.Properties['updatedAt']) { $slot.updatedAt = $now } else { $slot | Add-Member -NotePropertyName updatedAt -NotePropertyValue $now }
    Save-State $script:Slots
  }
  Json $ctx 200 (Slots-Json)
}

function Handle($ctx) {
  $req = $ctx.Request
  $path = $req.Url.AbsolutePath
  $m = $req.HttpMethod
  if ($path -eq '/' -and $m -eq 'GET') {
    $ctx.Response.Headers.Add('Content-Security-Policy', "default-src 'self'; style-src 'unsafe-inline'; script-src 'unsafe-inline'")
    $ctx.Response.Headers.Add('X-Frame-Options', 'DENY')
    Send $ctx 200 'text/html' ([IO.File]::ReadAllText((Join-Path $Root 'index.html'), $Utf8)); return
  }
  if (-not $path.StartsWith('/api/')) { Send $ctx 404 'text/plain' 'not found'; return }
  if ($m -ne 'GET' -and $req.Headers['X-Board'] -ne '1') { Err $ctx 403 'forbidden'; return }
  $f = @{}
  if ($m -ne 'GET') { $f = Read-Form $req }

  if ($path -eq '/api/status' -and $m -eq 'GET') {
    $loggedIn = ((Get-Session $req) -ne $null)
    Json $ctx 200 (ConvertTo-Json -InputObject @{ configured = (Pw-Configured); loggedIn = $loggedIn } -Compress); return
  }
  if ($path -eq '/api/setup' -and $m -eq 'POST') {
    if (Pw-Configured) { Err $ctx 409 'password already set'; return }
    $pw = ''; if ($f.ContainsKey('password')) { $pw = $f['password'] }
    if ($pw.Length -lt 8) { Err $ctx 400 'use at least 8 characters'; return }
    Set-Password $pw
    New-Session $ctx.Response; Json $ctx 200 '{}'; return
  }
  if ($path -eq '/api/login' -and $m -eq 'POST') {
    if ([DateTime]::UtcNow -lt $script:LockedUntil) { Err $ctx 429 'too many attempts, wait a minute'; return }
    $pw = ''; if ($f.ContainsKey('password')) { $pw = $f['password'] }
    if (-not (Check-Password $pw)) {
      $script:Fails++
      if ($script:Fails -ge 5) { $script:LockedUntil = [DateTime]::UtcNow.AddMinutes(1); $script:Fails = 0 }
      Err $ctx 401 'wrong password'; return
    }
    $script:Fails = 0
    New-Session $ctx.Response; Json $ctx 200 '{}'; return
  }
  if ($path -eq '/api/logout' -and $m -eq 'POST') {
    $t = Get-Session $req; if ($t) { $script:Sessions.Remove($t) }
    $ctx.Response.Headers.Add('Set-Cookie', 'sid=; Path=/; Max-Age=0; HttpOnly; SameSite=Strict')
    Json $ctx 200 '{}'; return
  }
  if ((Get-Session $req) -eq $null) { Err $ctx 401 'login required'; return }
  if ($path -eq '/api/slots' -and $m -eq 'GET') { Json $ctx 200 (Slots-Json); return }
  if ($path.StartsWith('/api/slots/') -and $m -eq 'PUT') { Edit-Slot $ctx $path.Substring(11) $f; return }
  if ($path -eq '/api/log' -and $m -eq 'GET') { Json $ctx 200 (Read-Log 300); return }
  Err $ctx 404 'not found'
}

# ---------- start ----------
if (-not (Verify-Log)) { Write-Host 'WARNING: the edit log fails its integrity check. The file data\edit-log.jsonl was changed outside this program.' -ForegroundColor Red }
$listener = New-Object System.Net.HttpListener
$mode = 'this PC and other devices on the network'
try {
  $listener.Prefixes.Add("http://+:$Port/")
  $listener.Start()
} catch {
  $listener = New-Object System.Net.HttpListener
  $listener.Prefixes.Add("http://localhost:$Port/")
  $listener.Start()
  $mode = 'this PC only (run setup-network.bat once to allow other devices)'
}
Write-Host "Casa Lili room board is running: http://localhost:$Port/  [$mode]"
Write-Host 'Leave this window open. Close it to stop.'
while ($listener.IsListening) {
  $ctx = $listener.GetContext()
  try { Handle $ctx } catch {
    Write-Host ("error: " + $_.Exception.Message)
    try { Err $ctx 500 'server error' } catch { }
  }
}
