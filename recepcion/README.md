# Casa Lili · Recepción

Aplicación local ASP.NET Core 10, Razor Pages y SQLite para las ocho habitaciones del hotel. Para el uso en recepción, lea [LEEME.md](LEEME.md).

## Desarrollo

Con .NET SDK 10 en Linux ejecute `bash run-local.sh`. Se le pedirá la contraseña inicial para admin y se usará el puerto local 8092. Los datos se guardan en ~/.local/share/casalili-datos. Use una carpeta independiente para pruebas. En otras plataformas compile con `dotnet build`, defina LILI_DATA con una ruta privada, cree la cuenta con `dotnet bin/Debug/net10.0/CasaLili.dll user admin admin` y arranque con `dotnet bin/Debug/net10.0/CasaLili.dll`. No ejecute dos instancias sobre la misma base.

- LILI_DATA controla el directorio privado. Sin configurarlo, se usa var junto al ejecutable.
- LILI_PORT cambia el puerto de bucle local. LILI_REMOTE_HOST admite un único nombre DNS adicional para un proxy HTTPS privado local.
- LILI_BACKUP elige un directorio exclusivo para los archivos cifrados con permisos de escritura para la cuenta de servicio. Conserve la clave de recuperación por separado. La rotación se aplica al directorio de copias.
- `CasaLili backup` crea una instantánea manual. `CasaLili user NOMBRE desk` cambia la contraseña del usuario si ya existe e invalida sus sesiones.

## Pruebas y empaquetado

Con Python 3 y el proyecto compilado en Debug, ejecute desde esta carpeta:

    python3 tests/smoke.py
    LILI_TEST_IMAP=1 LILI_BROWSER_TEST=tests/browser.cjs python3 tests/smoke.py

El segundo comando requiere OpenSSL, Chrome y playwright-core disponible para Node. CHROME permite indicar el ejecutable local. Se crea un certificado temporal solo para el proceso de prueba, un servidor IMAP de prueba en bucle local y una base desechable. No se utiliza una cuenta real. El paquete para Windows x64 se genera con `bash package.sh` y requiere Python 3 y el SDK 10.

## Alcance del piloto

La exclusión de noches está en SQLite con una clave única por habitación y noche. Las transacciones verifican la versión del registro antes de escribir. Los importadores crean propuestas en una cola local y nunca envían información a los portales. Los formatos de correo usan etiquetas de texto, no extracción de PDF ni lectura de adjuntos. La identificación de reservas sin referencia es manual. No hay conexión directa con canales externos, cobro electrónico, reservas públicas ni programación de copias fuera del equipo.

Pruebe las exportaciones reales con datos anonimizados primero. Antes del uso operativo valide Windows, el rendimiento con el volumen esperado, respaldos externos, el proveedor IMAP, privacidad, procedimientos de registro de menores y requisitos vigentes de TRA/SIRE. Los informes son operativos y no sustituyen la contabilidad.
