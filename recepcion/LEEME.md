# Casa Lili · Recepción

Guía para el piloto en Windows 11 x64. El paquete incluye el entorno de .NET. No hace falta instalar Python, Java ni Docker.

Para usar celulares, complete primero la instalación local y luego siga [Acceso privado desde celulares](#acceso-privado-desde-celulares).

## Instalación

1. Descomprima el ZIP en una carpeta local. Verifique la procedencia antes de ejecutar el instalador. El paquete de prueba no está firmado.
2. Desde una consola de PowerShell como administrador, entre en esa carpeta y ejecute `.\Install.ps1`. La instalación crea un servicio local llamado CasaLili y un acceso directo. Respete las políticas de ejecución del equipo.
3. Cree claves diferentes y largas para **admin** y **recepcion**. El programa no muestra las claves al escribirlas. Use cuentas individuales para cada empleado antes de trabajar con huéspedes.
4. Abra **Casa Lili** o visite http://127.0.0.1:8092/ en el equipo de recepción. Entre como admin y revise **Sistema**. Haga una copia de prueba, guarde la clave de recuperación en un lugar seguro separado y compruebe la restauración.
5. Pruebe sin internet, reinicie Windows, confirme que abre de nuevo y haga un ensayo con datos ficticios. El instalador solo admite una instalación limpia. No lo vuelva a ejecutar sobre una carpeta existente.

Ubicación de la aplicación: C:\Program Files\CasaLili. Los datos quedan en la carpeta var. Para crear un usuario o cambiar su contraseña, ejecute desde PowerShell como administrador en la carpeta del programa:

    .\CasaLili.exe user maria desk

El rol desk permite atender al huésped, registrar abonos y preparar reportes. El rol admin también puede importar registros, exportar información, revisar el negocio y gestionar respaldos. Cerrar sesión al entregar el turno. Mantener el disco cifrado y el bloqueo automático de Windows. La base activa y la configuración del correo contienen información privada en el disco.

## Uso diario

- **Hoy** → **Registrar llegada** para una reserva. Revise las fechas y la identidad de quienes realmente llegaron. Para una visita nueva elija **Llegó sin reserva**. En un grupo agregue acompañantes en la misma estadía. Indique si el valor de la habitación es total o por noche. Registre los abonos por separado.
- **Reservas** → elija una noche libre. La fecha de salida es el primer día que se puede volver a reservar. Las habitaciones 6 y 8 se dejan como última opción. Si alguien se queda más tiempo, actualice la salida y el precio.
- **Ya salió** → revise el saldo y confirme. Después de limpiar la habitación elija **Confirmar limpieza**. El sistema no cobra automáticamente.
- **Huéspedes** → busque por nombre, habitación o código y corrija datos. Las reservas se cancelan sin borrar su historial.
- **Reportes** → revise TRA y cada entrada o salida SIRE aplicable. Verifique las fichas con los portales oficiales y confirme allí el envío. El botón local solo deja constancia. Las fichas son ayudas manuales. Verifique plazos, requisitos y autorizaciones vigentes antes de usar información real.
- **Negocio** → filtre por período para consultar canales, fuentes y cobros. Los archivos descargados incluyen **todo** el historial. Guárdelos en un lugar protegido.

## Importar

En **Importar** elija el origen y el archivo local. Se admiten CSV UTF-8 con coma, punto y coma o tabulador, XLS, XLSX y mensajes EML, uno por vez. Use fechas AAAA-MM-DD y montos enteros en COP. Descargue la plantilla de ejemplo y sustituya la fila ficticia. Máximo recomendado 9 MB por archivo.

- Booking.com y Airbnb: use las exportaciones de su cuenta. Los nombres de columnas cambian por idioma y versión. Confirme fechas, moneda, valor bruto, comisión y habitación. Los datos de quien reserva pueden diferir del huésped real.
- Casa Lili: el libro mejorado cruza **Reservas** y **Huespedes** por ID. En el libro antiguo cada fila es de una persona. Agrupe manualmente a sus acompañantes y descarte las filas sobrantes para evitar cobros repetidos.
- El contenido reconocido queda en borradores. Los datos idénticos ya procesados se omiten. Si coincide la plataforma y el código, **Comparar** conserva los datos locales hasta que usted aplique los cambios. Una modificación o cancelación nunca cambia la disponibilidad por sí sola. Verifique duplicados sin referencia, reservas de varias habitaciones, fechas ambiguas y cambios antiguos en la fuente. Cada registro corresponde a una habitación. Para varias, asigne un sufijo de referencia distinto a cada habitación y reparta el importe.
- Las filas pasadas se guardan como historial sin inventar llegadas ni pagos. No considere una reserva una prueba de que alguien se hospedó.

## Correo opcional

Puede guardar un correo como archivo .eml e importarlo sin conectar el buzón. Para recepción automática utilice una cuenta dedicada con acceso IMAP por TLS y una carpeta llamada Reservas. Cree reglas en el proveedor para recibir allí únicamente notificaciones de reservas. No use la bandeja general.

1. Copie imap.example.json a C:\Program Files\CasaLili\var\imap.json. Rellene host, puerto, usuario, contraseña de aplicación y carpeta IMAP exacta. Use permisos restringidos. Nunca suba credenciales a Git ni las envíe por chat. El archivo contiene el secreto en texto legible. Si el proveedor exige OAuth, use EML mientras se implementa ese conector.
2. Abra **Sistema** → **Revisar correo**. Hay una revisión cada 10 minutos, hasta 50 mensajes nuevos por ciclo, tamaño máximo 5 MB. No se mueve, marca ni elimina correo. El programa interpreta textos y tablas HTML con campos identificables. No sigue enlaces ni procesa adjuntos.
3. Confirme los datos en **Importar**. El remitente de un correo no garantiza su autenticidad. Revise avisos por UID en **Sistema** si el formato no se reconoce y complete esas reservas a mano. Se puede volver a importar el EML. Quite imap.json para desactivar futuras consultas.

## Copias y recuperación

Se crea una instantánea al iniciar y cada hora, con cifrado AES-GCM. Por defecto se guardan en var\copias, las últimas 48 y una por fecha de los últimos 30 días con copias. Esto no protege de la pérdida del equipo. Copie periódicamente los archivos .lili a otro dispositivo controlado por el hotel. Conserve var\recovery.key por separado. Si pierde la clave no podrá descifrar las copias.

Pruebe una recuperación a una ruta nueva, en una carpeta privada, desde el directorio de la aplicación. El programa comprueba integridad y no reemplaza archivos existentes.

    .\CasaLili.exe restore D:\copias\ejemplo.lili E:\clave\recovery.key .\var\prueba.db

La copia contiene SQLite, incluidas cuentas, borradores, pagos e historial. No incluye imap.json, claves de sesión ni la clave de recuperación. El archivo restaurado queda sin cifrado de aplicación. Antes de sustituir la base real, detenga CasaLili, preserve juntos hotel.db y sus archivos auxiliares -wal y -shm, y valide la restauración. Nunca sincronice la base activa. Para actualizar, detenga el servicio, haga una copia verificada y conserve var intacta al sustituir los archivos de programa.

## Acceso privado desde celulares

### 1. Preparar el PC una sola vez

Compruebe que abre http://127.0.0.1:8092/ en recepción. En Windows, configure la suspensión en **Nunca** cuando el equipo esté conectado a la corriente. La pantalla sí puede apagarse. Si es portátil, revise también qué sucede al cerrar la tapa.

Para una instalación nueva, descargue el [MSI estable de Tailscale para Windows amd64](https://pkgs.tailscale.com/stable/), guárdelo como **tailscale.msi** en Descargas y abra **PowerShell como administrador**. Si ya tiene Tailscale, pase al paso 2.

~~~powershell
Set-Location "$HOME\Downloads"
$msi = Get-Item .\tailscale.msi -ErrorAction Stop
if ((Get-AuthenticodeSignature $msi.FullName).Status -ne 'Valid') { throw 'Verifique la firma del instalador.' }
$setup = Start-Process msiexec.exe -ArgumentList '/i tailscale.msi /qn TS_NOLAUNCH=1 TS_WINUI=0 /norestart' -Wait -PassThru
if ($setup.ExitCode -eq 3010) { throw 'Reinicie Windows y siga con el paso 2.' }
if ($setup.ExitCode -ne 0) { throw "Error de instalación $($setup.ExitCode)" }
~~~

La instalación es silenciosa. Evita abrir la interfaz al instalar y omite WinUI y sus dependencias en versiones compatibles. Puede quedar un icono en la bandeja.

### 2. Conectar el hotel

En PowerShell como administrador ejecute lo siguiente y abra el enlace que aparezca para iniciar sesión con la cuenta del hotel.

~~~powershell
$ts = "$env:ProgramFiles\Tailscale\tailscale.exe"
& $ts up --unattended=true
~~~

En la [consola de Tailscale](https://login.tailscale.com/admin), invite a cada empleado con su propia cuenta. En **Access controls**, limite el acceso al puerto TCP 443 de este PC al personal autorizado. Revise que ninguna regla general conceda acceso a los demás. No comparta la cuenta de administrador. No abra puertos en el router ni use Funnel.

### 3. Activar el enlace privado

En la misma ventana ejecute lo siguiente. Si Tailscale pide activar HTTPS o Serve, abra su enlace y confirme. Repita el comando si hace falta.

~~~powershell
& $ts serve --bg http://127.0.0.1:8092
& $ts serve status
~~~

Compruebe que aparece una dirección HTTPS privada que apunta al puerto 8092. Luego ejecute este bloque completo. Guarda el nombre de red solo para Casa Lili y reinicia el servicio. Hágalo cuando nadie esté registrando huéspedes.

~~~powershell
$ErrorActionPreference = 'Stop'
$dns = ((& $ts status --json | ConvertFrom-Json).Self.DNSName).TrimEnd('.')
if ($dns -notmatch '^[a-zA-Z0-9.-]+\.ts\.net$') { throw 'Compruebe la conexión y MagicDNS.' }
$key = 'HKLM:\SYSTEM\CurrentControlSet\Services\CasaLili'
$old = (Get-ItemProperty -Path $key).Environment
$vars = @($old | Where-Object { $_ -and $_ -notlike 'LILI_REMOTE_HOST=*' })
$vars += "LILI_REMOTE_HOST=$dns"
New-ItemProperty -Path $key -Name Environment -PropertyType MultiString -Value $vars -Force | Out-Null
Restart-Service CasaLili
Write-Host "Enlace para los celulares: https://$dns/"
~~~

Puede cerrar PowerShell. Guarde ese enlace. La dirección 127.0.0.1 solo funciona en el PC de recepción.

### 4. Preparar cada celular

1. Instale Tailscale desde [Google Play para Android](https://tailscale.com/docs/install/android) o [App Store para iPhone](https://tailscale.com/docs/install/ios).
2. Entre con la cuenta invitada al hotel, acepte la conexión VPN y compruebe que Tailscale esté conectado.
3. Abra el enlace HTTPS del paso 3 e inicie sesión con la cuenta personal de Casa Lili.
4. **Android** · Chrome → ⋮ → Agregar a la pantalla principal. **iPhone** · Safari → Compartir → Agregar a inicio. Ponga el nombre **Casa Lili**.

### 5. Comprobar y usar

Reinicie el PC. Antes de iniciar sesión en Windows, pruebe el acceso desde un celular autorizado con datos móviles y el Wi-Fi apagado. Confirme también que una cuenta sin permiso no puede acceder. Si falla, compruebe la conexión de Tailscale, la vigencia de las sesiones y el estado de los servicios.

~~~powershell
Get-Service CasaLili,Tailscale
& "$env:ProgramFiles\Tailscale\tailscale.exe" serve status
~~~

Para el uso diario, toque **Casa Lili** e inicie sesión si se lo pide. Si el PC se apaga o pierde internet, el acceso remoto deja de funcionar. La recepción en el PC puede seguir trabajando sin internet. Si se pierde un celular, revoque su acceso desde la consola.

[Instalación MSI](https://tailscale.com/docs/install/windows/msi) · [Inicio automático](https://tailscale.com/docs/how-to/run-unattended) · [Serve privado](https://tailscale.com/docs/features/tailscale-serve)
