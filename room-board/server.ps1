# Casa Lili: calendario de reservas. Windows PowerShell 5.1 o superior, sin instalar nada.
$ErrorActionPreference = 'Stop'
$Port = 8080
if ($env:HOTEL_PORT) { $Port = [int]$env:HOTEL_PORT }
$Root = $PSScriptRoot
$DataDir = Join-Path $Root 'datos'
if ($env:HOTEL_DATA) { $DataDir = $env:HOTEL_DATA }
$StateFile = Join-Path $DataDir 'bookings.json'
$LogFile = Join-Path $DataDir 'edit-log.jsonl'
$PwFile = Join-Path $DataDir 'password.txt'
$Utf8 = New-Object System.Text.UTF8Encoding($false)
$Inv = [System.Globalization.CultureInfo]::InvariantCulture
if (-not (Test-Path $DataDir)) { New-Item -ItemType Directory -Path $DataDir | Out-Null }

# id, nombre, tipo, piso, nota fija
$Rooms = @(
  @(1, 'Suite', 'suite', 2, ''),
  @(2, 'Doble', 'doble', 2, ''),
  @(3, 'Doble', 'doble', 2, ''),
  @(4, 'Mixta', 'mixta', 2, ''),
  @(5, 'Doble', 'doble', 2, ''),
  @(6, 'Doble', 'doble', 1, 'Solo si 1-5 y 7 llenas'),
  @(7, 'Mixta', 'mixta', 1, ''),
  @(8, 'Doble', 'doble', 1, 'Solo si 1 a 7 llenas')
)
function Room-Label([int]$id) { foreach ($r in $Rooms) { if ($r[0] -eq $id) { return ('Hab. ' + $r[0] + ' ' + $r[1]) } }; return ('Hab. ' + $id) }
function Rooms-Json {
  $a = @()
  foreach ($r in $Rooms) { $a += [pscustomobject]@{ id = $r[0]; name = $r[1]; kind = $r[2]; floor = $r[3]; note = $r[4] } }
  return ConvertTo-Json -InputObject @($a) -Compress
}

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
# Hora de Bogota (UTC-5 todo el anio). Formato compacto para que ConvertFrom-Json no lo vuelva fecha.
function NowBogota { return [DateTimeOffset]::UtcNow.ToOffset([TimeSpan]::FromHours(-5)).ToString("yyyyMMdd'T'HHmmss") + '-05' }

# ---------- fechas ----------
function Parse-Day([string]$s) {
  if ($s -notmatch '^\d{4}-\d{2}-\d{2}$') { return $null }
  $d = [datetime]::MinValue
  if (-not [datetime]::TryParseExact($s, 'yyyy-MM-dd', $Inv, [System.Globalization.DateTimeStyles]::None, [ref]$d)) { return $null }
  if ($d.Year -lt 2020 -or $d.Year -gt 2100) { return $null }
  return $d
}
function Nights-Between([string]$a, [string]$b) { return [int](((Parse-Day $b) - (Parse-Day $a)).TotalDays) }
function Fmt-Day([string]$s) { return (Parse-Day $s).ToString('dd/MM/yyyy', $Inv) }
function Fmt-Money($n) { if ($n -eq $null) { return 'sin precio' }; return ('$' + ([long]$n).ToString('N0', $Inv).Replace(',', '.')) }
function Summary($b) {
  $n = Nights-Between $b.checkIn $b.checkOut
  $nn = 'noches'; if ($n -eq 1) { $nn = 'noche' }
  $s = [string]$b.name + ' / ' + (Fmt-Day $b.checkIn) + ' a ' + (Fmt-Day $b.checkOut) + ' (' + $n + ' ' + $nn + ') / ' + (Fmt-Money $b.price)
  if ([string]$b.note -ne '') { $s += ' / nota: ' + [string]$b.note }
  return $s
}

# ---------- estado ----------
$script:NextId = 1
function Save-State($list) {
  $json = ConvertTo-Json -InputObject ([pscustomobject]@{ nextId = $script:NextId; bookings = @($list) }) -Depth 5
  $tmp = $StateFile + '.tmp'
  [IO.File]::WriteAllText($tmp, $json, $Utf8)
  Move-Item -Force -Path $tmp -Destination $StateFile
}
function Load-State {
  if (-not (Test-Path $StateFile)) { return @() }
  $o = ([IO.File]::ReadAllText($StateFile, $Utf8)) | ConvertFrom-Json
  $script:NextId = [int]$o.nextId
  $out = @()
  foreach ($b in @($o.bookings)) {
    if ($b -eq $null) { continue }
    $p = $null; if ($b.price -ne $null) { $p = [long]$b.price }
    $out += [pscustomobject]@{ id = [int]$b.id; room = [int]$b.room; checkIn = [string]$b.checkIn; checkOut = [string]$b.checkOut; name = [string]$b.name; price = $p; note = [string]$b.note; updatedAt = [string]$b.updatedAt }
  }
  return $out
}
$script:Bookings = @(Load-State)

# ---------- registro (solo se agrega, encadenado con hash) ----------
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

# ---------- clave y sesiones ----------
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

# ---------- http ----------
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
function Bookings-Json {
  $a = @()
  foreach ($b in $script:Bookings) { $a += [pscustomobject]@{ id = $b.id; room = $b.room; checkIn = $b.checkIn; checkOut = $b.checkOut; name = $b.name; price = $b.price; note = $b.note; updatedAt = $b.updatedAt } }
  return ConvertTo-Json -InputObject @($a) -Compress
}

# Valida los campos. Devuelve un objeto con los valores limpios o un texto de error.
function Read-Booking($f) {
  $room = 0
  if (-not ($f.ContainsKey('room') -and [int]::TryParse($f['room'], [ref]$room)) -or $room -lt 1 -or $room -gt 8) { return 'Habitación no válida.' }
  $in = ''; if ($f.ContainsKey('checkIn')) { $in = $f['checkIn'].Trim() }
  $out = ''; if ($f.ContainsKey('checkOut')) { $out = $f['checkOut'].Trim() }
  if ($null -eq (Parse-Day $in) -or $null -eq (Parse-Day $out)) { return 'Fechas no válidas.' }
  $n = Nights-Between $in $out
  if ($n -lt 1) { return 'La salida debe ser después de la llegada (mínimo 1 noche).' }
  if ($n -gt 90) { return 'Máximo 90 noches por reserva.' }
  $name = ''; if ($f.ContainsKey('name')) { $name = $f['name'].Trim() }
  if ($name -eq '') { return 'Escribe el nombre.' }
  if ($name.Length -gt 120) { return 'El nombre es muy largo (máximo 120).' }
  $note = ''; if ($f.ContainsKey('note')) { $note = $f['note'].Trim() }
  if ($note.Length -gt 500) { return 'La nota es muy larga (máximo 500).' }
  $raw = ''; if ($f.ContainsKey('price')) { $raw = ($f['price'] -replace '[.,$\s]', '') }
  $price = $null
  if ($raw -eq '') { return 'Escribe el precio.' }
  if ($raw -ne '') {
    if ($raw -notmatch '^\d{1,10}$') { return 'El precio debe ser un número entero de pesos.' }
    $price = [long]$raw
  }
  return [pscustomobject]@{ room = $room; checkIn = $in; checkOut = $out; name = $name; price = $price; note = $note }
}
function Find-Overlap($v, [int]$exceptId) {
  foreach ($b in $script:Bookings) {
    if ($b.id -eq $exceptId -or $b.room -ne $v.room) { continue }
    if ([string]::CompareOrdinal($v.checkIn, $b.checkOut) -lt 0 -and [string]::CompareOrdinal($b.checkIn, $v.checkOut) -lt 0) { return $b }
  }
  return $null
}

function Room8-Free($v, [int]$exceptId, $need) {
  # habitaciones 1-7 que tienen alguna noche libre dentro de la estadía
  $free = @()
  $d0 = Parse-Day $v.checkIn; $n = Nights-Between $v.checkIn $v.checkOut
  foreach ($r in $need) {
    $hasFree = $false
    for ($i = 0; $i -lt $n; $i++) {
      $day = $d0.AddDays($i).ToString('yyyy-MM-dd', $Inv)
      $busy = $false
      foreach ($b in $script:Bookings) {
        if ($b.id -eq $exceptId -or $b.room -ne $r) { continue }
        if ([string]::CompareOrdinal($b.checkIn, $day) -le 0 -and [string]::CompareOrdinal($day, $b.checkOut) -lt 0) { $busy = $true; break }
      }
      if (-not $busy) { $hasFree = $true; break }
    }
    if ($hasFree) { $free += $r }
  }
  return $free
}
function Room8-Error($v, [int]$exceptId) {
  if ($v.room -ne 8 -and $v.room -ne 6) { return $null }
  if ($v.room -eq 8) { $need = @(1,2,3,4,5,6,7); $txt = 'La habitación 8 solo se usa cuando las otras 7 están llenas.' }
  else { $need = @(1,2,3,4,5,7); $txt = 'La habitación 6 solo se usa cuando las habitaciones 1 a 5 y la 7 están llenas.' }
  $free = Room8-Free $v $exceptId $need
  if ($free.Count -gt 0) { return ($txt + ' En esas noches aún hay libres: hab. ' + ($free -join ', ') + '.') }
  return $null
}
function Create-Booking($ctx, $f) {
  $v = Read-Booking $f
  if ($v -is [string]) { Err $ctx 400 $v; return }
  $r8 = Room8-Error $v 0
  if ($r8) { Err $ctx 409 $r8; return }
  $o = Find-Overlap $v 0
  if ($o) { Err $ctx 409 ('Esa habitación ya está ocupada: ' + $o.name + ', del ' + (Fmt-Day $o.checkIn) + ' al ' + (Fmt-Day $o.checkOut) + '.'); return }
  $now = NowBogota
  $b = [pscustomobject]@{ id = $script:NextId; room = $v.room; checkIn = $v.checkIn; checkOut = $v.checkOut; name = $v.name; price = $v.price; note = $v.note; updatedAt = $now }
  # primero el registro: un cambio nunca existe sin su fila
  Add-Log $now (Room-Label $v.room) 'reserva' '' (Summary $b)
  $script:NextId++
  $script:Bookings = @($script:Bookings) + @($b)
  Save-State $script:Bookings
  Json $ctx 200 (Bookings-Json)
}
function Edit-Booking($ctx, [string]$idStr, $f) {
  $id = 0
  if (-not [int]::TryParse($idStr, [ref]$id)) { Err $ctx 404 'No existe esa reserva.'; return }
  $cur = $null
  foreach ($b in $script:Bookings) { if ($b.id -eq $id) { $cur = $b } }
  if (-not $cur) { Err $ctx 404 'No existe esa reserva.'; return }
  $v = Read-Booking $f
  if ($v -is [string]) { Err $ctx 400 $v; return }
  $same = ($cur.room -eq $v.room -and $cur.checkIn -eq $v.checkIn -and $cur.checkOut -eq $v.checkOut)
  $r8 = $null; if (-not $same) { $r8 = Room8-Error $v $id }
  if ($r8) { Err $ctx 409 $r8; return }
  $o = Find-Overlap $v $id
  if ($o) { Err $ctx 409 ('Esa habitación ya está ocupada: ' + $o.name + ', del ' + (Fmt-Day $o.checkIn) + ' al ' + (Fmt-Day $o.checkOut) + '.'); return }
  $old = Summary $cur
  $oldRoom = Room-Label $cur.room
  $now = NowBogota
  $new = [pscustomobject]@{ id = $cur.id; room = $v.room; checkIn = $v.checkIn; checkOut = $v.checkOut; name = $v.name; price = $v.price; note = $v.note; updatedAt = $now }
  $newSum = Summary $new
  $changed = ($old -ne $newSum) -or ($cur.room -ne $v.room)
  if ($changed) {
    $slotLabel = $oldRoom; if ($cur.room -ne $v.room) { $slotLabel = $oldRoom + ' > ' + (Room-Label $v.room) }
    Add-Log $now $slotLabel 'reserva' $old $newSum
    $list = @()
    foreach ($b in $script:Bookings) { if ($b.id -eq $id) { $list += $new } else { $list += $b } }
    $script:Bookings = $list
    Save-State $script:Bookings
  }
  Json $ctx 200 (Bookings-Json)
}
function Delete-Booking($ctx, [string]$idStr) {
  $id = 0
  if (-not [int]::TryParse($idStr, [ref]$id)) { Err $ctx 404 'No existe esa reserva.'; return }
  $cur = $null
  foreach ($b in $script:Bookings) { if ($b.id -eq $id) { $cur = $b } }
  if (-not $cur) { Err $ctx 404 'No existe esa reserva.'; return }
  Add-Log (NowBogota) (Room-Label $cur.room) 'reserva' (Summary $cur) ''
  $list = @()
  foreach ($b in $script:Bookings) { if ($b.id -ne $id) { $list += $b } }
  $script:Bookings = $list
  Save-State $script:Bookings
  Json $ctx 200 (Bookings-Json)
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
  if (-not $path.StartsWith('/api/')) { Send $ctx 404 'text/plain' 'no encontrado'; return }
  if ($m -ne 'GET' -and $req.Headers['X-Board'] -ne '1') { Err $ctx 403 'Prohibido.'; return }
  $f = @{}
  if ($m -eq 'POST' -or $m -eq 'PUT') { $f = Read-Form $req }

  if ($path -eq '/api/status' -and $m -eq 'GET') {
    $loggedIn = ((Get-Session $req) -ne $null)
    Json $ctx 200 (ConvertTo-Json -InputObject @{ configured = (Pw-Configured); loggedIn = $loggedIn } -Compress); return
  }
  if ($path -eq '/api/setup' -and $m -eq 'POST') {
    if (Pw-Configured) { Err $ctx 409 'La clave ya existe.'; return }
    $pw = ''; if ($f.ContainsKey('password')) { $pw = $f['password'] }
    if ($pw.Length -lt 8) { Err $ctx 400 'Usa al menos 8 caracteres.'; return }
    Set-Password $pw
    New-Session $ctx.Response; Json $ctx 200 '{}'; return
  }
  if ($path -eq '/api/login' -and $m -eq 'POST') {
    if ([DateTime]::UtcNow -lt $script:LockedUntil) { Err $ctx 429 'Demasiados intentos. Espera un minuto.'; return }
    $pw = ''; if ($f.ContainsKey('password')) { $pw = $f['password'] }
    if (-not (Check-Password $pw)) {
      $script:Fails++
      if ($script:Fails -ge 5) { $script:LockedUntil = [DateTime]::UtcNow.AddMinutes(1); $script:Fails = 0 }
      Err $ctx 401 'Clave incorrecta.'; return
    }
    $script:Fails = 0
    New-Session $ctx.Response; Json $ctx 200 '{}'; return
  }
  if ($path -eq '/api/logout' -and $m -eq 'POST') {
    $t = Get-Session $req; if ($t) { $script:Sessions.Remove($t) }
    $ctx.Response.Headers.Add('Set-Cookie', 'sid=; Path=/; Max-Age=0; HttpOnly; SameSite=Strict')
    Json $ctx 200 '{}'; return
  }
  if ((Get-Session $req) -eq $null) { Err $ctx 401 'Inicia sesión.'; return }
  if ($path -eq '/api/rooms' -and $m -eq 'GET') { Json $ctx 200 (Rooms-Json); return }
  if ($path -eq '/api/bookings' -and $m -eq 'GET') { Json $ctx 200 (Bookings-Json); return }
  if ($path -eq '/api/bookings' -and $m -eq 'POST') { Create-Booking $ctx $f; return }
  if ($path.StartsWith('/api/bookings/') -and $m -eq 'PUT') { Edit-Booking $ctx $path.Substring(14) $f; return }
  if ($path.StartsWith('/api/bookings/') -and $m -eq 'DELETE') { Delete-Booking $ctx $path.Substring(14); return }
  if ($path -eq '/api/log' -and $m -eq 'GET') { Json $ctx 200 (Read-Log 300); return }
  Err $ctx 404 'No encontrado.'
}

# ---------- inicio ----------
if (-not (Verify-Log)) { Write-Host 'AVISO: el registro de cambios no pasa la verificación. El archivo datos\edit-log.jsonl fue modificado fuera de este programa.' -ForegroundColor Red }
$listener = New-Object System.Net.HttpListener
$mode = 'este PC y otros dispositivos de la red'
if ($env:HOTEL_BIND -eq 'localhost') {
  $listener.Prefixes.Add("http://localhost:$Port/")
  $listener.Start()
  $mode = 'solo este PC (HOTEL_BIND=localhost)'
} else {
  try {
    $listener.Prefixes.Add("http://+:$Port/")
    $listener.Start()
  } catch {
    $listener = New-Object System.Net.HttpListener
    $listener.Prefixes.Add("http://localhost:$Port/")
    $listener.Start()
    $mode = 'solo este PC (ejecuta setup-network.bat una vez para permitir otros dispositivos)'
  }
}
Write-Host "Casa Lili, calendario de reservas: http://localhost:$Port/  [$mode]"
Write-Host 'Deja esta ventana abierta. Ciérrala para apagar.'
while ($listener.IsListening) {
  $ctx = $listener.GetContext()
  try { Handle $ctx } catch {
    Write-Host ("error: " + $_.Exception.Message)
    try { Err $ctx 500 'Error del servidor.' } catch { }
  }
}
