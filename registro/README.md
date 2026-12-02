# Registro de huéspedes - Casa Lili

Libro de registro de huéspedes rápido para recepción, con reporte ordenado.
Reemplaza la fila manual del Excel: mismas columnas del libro original
(`datos/HUESPEDES_replica.xlsx`), más tipo de documento y notas.

## Requisitos

- Python 3.8 o superior (una sola instalación: https://www.python.org/downloads/,
  marcando "Add python.exe to PATH"). No necesita nada más: sin pip, sin internet.

## Uso (Windows)

1. Doble clic en `run.bat` (o `python app.py` en esta carpeta).
2. Se abre http://localhost:8090 en el navegador.
3. Guardar un registro toma segundos: fecha y hora de ingreso ya vienen
   diligenciadas; solo nombre, tipo y número de documento son obligatorios.
4. El botón "Ver reporte" muestra la tabla ordenada, con filtro por fechas,
   impresión y descarga en CSV (con los nombres de columna del libro original,
   lista para pegar en Excel).

## Datos

- Todo queda en `datos/registro.db` (SQLite), en esta misma carpeta. Esa
  carpeta no se sube al repo (ver `.gitignore`).
- Puerto por defecto: 8090 (el room-board y el back-office usan 8080;
  así no chocan). Para cambiarlo: `set PUERTO=8000` antes de ejecutar.
- Sin contraseña todavía: usar solo en el PC de recepción o en la red local.
  No cargar datos reales de huéspedes hasta tener respaldo y acceso
  controlado (pendiente de discusión).

## Campos

Fecha y hora de ingreso (automáticas), fecha y hora de salida (botón
"1 noche" las rellena), nombre y apellido, tipo de documento
(CC, TI, CE, PAS, PPT, OTRO), número de documento, fecha de nacimiento,
país, medio de contacto (Presencial, Booking, WhatsApp, Google, Airbnb,
Instagram, Oficina de turismo, Convenio empresa, Otro), número de reserva,
habitación (1-8), correo, teléfono, ciudad, valor (COP) y notas.

Las listas de canales, tipos de documento y países salen de la hoja
`Listas` de `datos/RESERVAS_mejorado.xlsx`.
