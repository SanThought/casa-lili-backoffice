# Diagramas - Casa Lili back-office

## Arquitectura y flujo de datos

```mermaid
flowchart LR
    subgraph LAN["PC de recepción (Windows) + teléfonos en la red local"]
        UI["Navegador<br/>formulario de registro + reporte"]
        APP["app.py · puerto 8090<br/>Python 3 (http.server)"]
        DB[("SQLite<br/>registro/datos/registro.db")]
        UI --> APP --> DB
    end
    APP --> REP["Reporte web + CSV<br/>(columnas del libro original)"]
    REP --> XL["Libros Excel<br/>repo: datos/*.xlsx"]
    GH[("GitHub privado<br/>SanThought/casa-lili-backoffice<br/>código + datos/")]
    LAN -. "respaldo del código (git)" .-> GH
    CF["Acceso remoto privado<br/>Cloudflare Zero Trust<br/>(planeado, sin empezar)"]
    CF -.-> APP
    RB["room-board :8080<br/>tablero de habitaciones<br/>(pieza separada, misma PC)"]
    RB -.- LAN
    style CF stroke-dasharray:5 5
```

Construido: el registro local (navegador -> app.py -> SQLite), el reporte con
CSV y el repo como respaldo. Planeado (línea punteada): acceso remoto privado
por Cloudflare Zero Trust. room-board es una pieza separada en la misma PC.

## Stack tecnológico

```mermaid
flowchart TB
    subgraph C["Construido y funcionando (local)"]
        direction TB
        L1["Interfaz: HTML + CSS + JS puro · móvil primero · español"]
        L2["Servidor: Python 3, solo librería estándar · sin pip, sin internet"]
        L3["Datos: SQLite local · registro/datos/ (no se sube al repo)"]
        L4["Equipo: Windows · run.bat · puerto 8090 · red local"]
        L1 --> L2 --> L3 --> L4
    end
    C --> GH["Repo: GitHub privado, rama main<br/>carpetas por pieza (registro/, room-board/, datos/)"]
    subgraph P["Planeado (no construido)"]
        direction TB
        P1["Acceso remoto privado: Cloudflare Zero Trust"]
        P2["Respaldos automáticos de la base de datos"]
        P3["Vínculo con los libros Excel históricos"]
    end
    GH -.-> P
```

Construido: las cuatro capas locales (interfaz, servidor, datos, equipo) y el
repo. Planeado: respaldos automáticos, vínculo con los libros Excel y acceso
remoto.

Fuentes editables: `arquitectura.mmd` y `stack-tecnologico.mmd` en esta misma
carpeta. Las imágenes PNG se generan con `npx @mermaid-js/mermaid-cli`.
