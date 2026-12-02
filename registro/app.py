#!/usr/bin/env python3
"""Registro de huéspedes - Hotel Casa Lili.

Un solo archivo, solo la librería estándar de Python 3 (3.8+).
Guarda en SQLite local: datos/registro.db (no se sube al repo).

Uso:
    python app.py            # sirve en http://localhost:8090
    PUERTO=8000 python app.py
"""
import csv
import html
import io
import json
import os
import sqlite3
from datetime import date
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

BASE = os.path.dirname(os.path.abspath(__file__))
DB_DIR = os.path.join(BASE, "datos")
DB = os.path.join(DB_DIR, "registro.db")
PUERTO = int(os.environ.get("PUERTO", "8090"))

CAMPOS = ["fecha_ing", "hora_ing", "fecha_sal", "hora_sal", "nombre",
          "tipo_doc", "num_doc", "fecha_nac", "pais", "canal",
          "codigo_reserva", "habitacion", "correo", "telefono",
          "ciudad", "valor", "notas"]

SCHEMA = """
CREATE TABLE IF NOT EXISTS registros(
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    fecha_ing TEXT NOT NULL,
    hora_ing TEXT,
    fecha_sal TEXT,
    hora_sal TEXT,
    nombre TEXT NOT NULL,
    tipo_doc TEXT NOT NULL DEFAULT 'CC',
    num_doc TEXT NOT NULL,
    fecha_nac TEXT,
    pais TEXT,
    canal TEXT,
    codigo_reserva TEXT,
    habitacion TEXT,
    correo TEXT,
    telefono TEXT,
    ciudad TEXT,
    valor INTEGER,
    notas TEXT,
    creado_en TEXT NOT NULL DEFAULT (datetime('now','localtime'))
)
"""


def conectar():
    os.makedirs(DB_DIR, exist_ok=True)
    con = sqlite3.connect(DB)
    con.execute(SCHEMA)
    con.row_factory = sqlite3.Row
    return con


def f_fecha(iso):
    """2026-12-01 -> 01/12/2026"""
    if not iso:
        return ""
    try:
        a, m, d = iso.split("-")
        return f"{d}/{m}/{a}"
    except ValueError:
        return iso


def f_cop(v):
    """45000 -> $ 45.000"""
    if v is None:
        return ""
    return "$ " + f"{int(v):,}".replace(",", ".")


def noches(r):
    if not r["fecha_ing"] or not r["fecha_sal"]:
        return ""
    try:
        return (date.fromisoformat(r["fecha_sal"]) - date.fromisoformat(r["fecha_ing"])).days
    except ValueError:
        return ""


class App(BaseHTTPRequestHandler):
    def _json(self, obj, code=200):
        cuerpo = json.dumps(obj, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(cuerpo)))
        self.end_headers()
        self.wfile.write(cuerpo)

    def _texto(self, cuerpo, tipo="text/html; charset=utf-8", code=200,
               nombre=None):
        if isinstance(cuerpo, str):
            cuerpo = cuerpo.encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", tipo)
        self.send_header("Content-Length", str(len(cuerpo)))
        if nombre:
            self.send_header("Content-Disposition",
                             f'attachment; filename="{nombre}"')
        self.end_headers()
        self.wfile.write(cuerpo)

    def log_message(self, *a):
        pass

    def do_GET(self):
        u = urlparse(self.path)
        q = parse_qs(u.query)
        if u.path == "/":
            with open(os.path.join(BASE, "static", "index.html"),
                      encoding="utf-8") as f:
                self._texto(f.read())
        elif u.path == "/api/registros":
            self._json({"registros": buscar(q)})
        elif u.path == "/reporte":
            self._texto(reporte_html(q))
        elif u.path == "/reporte.csv":
            self._texto(reporte_csv(q), tipo="text/csv; charset=utf-8",
                        nombre="registro-casa-lili.csv")
        else:
            self._texto("No encontrado", code=404)

    def do_POST(self):
        u = urlparse(self.path)
        if u.path != "/api/registros":
            self._json({"error": "ruta desconocida"}, 404)
            return
        try:
            datos = json.loads(self.rfile.read(
                int(self.headers.get("Content-Length", 0))).decode("utf-8"))
        except (ValueError, UnicodeDecodeError):
            self._json({"error": "JSON inválido"}, 400)
            return
        falta = [c for c in ("nombre", "tipo_doc", "num_doc", "fecha_ing")
                 if not str(datos.get(c) or "").strip()]
        if falta:
            self._json({"error": "Faltan: " + ", ".join(falta)}, 400)
            return
        fila = {c: (str(datos.get(c) or "").strip() or None) for c in CAMPOS}
        if datos.get("valor") not in (None, ""):
            try:
                fila["valor"] = int(str(datos["valor"]).replace(".", "").replace(",", ""))
            except ValueError:
                self._json({"error": "Valor inválido"}, 400)
                return
        con = conectar()
        cur = con.execute(
            "INSERT INTO registros (" + ",".join(CAMPOS) + ") VALUES (" +
            ",".join("?" for _ in CAMPOS) + ")",
            [fila[c] for c in CAMPOS])
        con.commit()
        self._json({"ok": True, "id": cur.lastrowid})
        con.close()

    def do_DELETE(self):
        u = urlparse(self.path)
        if u.path == "/api/registros":
            rid = parse_qs(u.query).get("id", [""])[0]
            con = conectar()
            con.execute("DELETE FROM registros WHERE id = ?", (rid,))
            con.commit()
            con.close()
            self._json({"ok": True})
        else:
            self._json({"error": "ruta desconocida"}, 404)


def buscar(q):
    sql = "SELECT * FROM registros WHERE 1=1"
    args = []
    if q.get("desde", [""])[0]:
        sql += " AND fecha_ing >= ?"
        args.append(q["desde"][0])
    if q.get("hasta", [""])[0]:
        sql += " AND fecha_ing <= ?"
        args.append(q["hasta"][0])
    if q.get("hoy", [""])[0]:
        sql += " AND fecha_ing = ?"
        args.append(date.today().isoformat())
    sql += " ORDER BY fecha_ing DESC, hora_ing DESC, id DESC LIMIT 500"
    con = conectar()
    filas = [dict(r) for r in con.execute(sql, args)]
    con.close()
    return filas


REPORTE_TPL = """<!doctype html>
<html lang="es"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Reporte - Registro Casa Lili</title>
<style>
 body{{font-family:system-ui,sans-serif;margin:1rem;color:#222}}
 h1{{font-size:1.2rem;margin:0 0 .5rem}}
 .f{{margin:.5rem 0;display:flex;gap:.5rem;flex-wrap:wrap;align-items:center}}
 input,button{{font-size:1rem;padding:.3rem .5rem}}
 table{{border-collapse:collapse;width:100%;font-size:.75rem;table-layout:fixed}}
 th,td{{border:1px solid #ccc;padding:.2rem .3rem;text-align:left;vertical-align:top;overflow:hidden;overflow-wrap:anywhere}}
 th{{background:#f0f0f0}}
 col.c-f{{width:5rem}} col.c-h{{width:3.2rem}} col.c-n{{width:2.6rem}} col.c-hab{{width:2.2rem}}
 col.c-doc{{width:6.5rem}} col.c-val{{width:4.5rem}}
 .tot{{margin:.6rem 0;font-weight:600}}
 .der{{text-align:right;white-space:nowrap}}
 @media print{{.f{{display:none}}}}
</style></head><body>
<h1>Reporte de registro - Casa Lili</h1>
<form class="f" method="get" action="/reporte">
  Desde <input type="date" name="desde" value="{desde}">
  Hasta <input type="date" name="hasta" value="{hasta}">
  <button>Filtrar</button>
  <a href="/reporte.csv?desde={desde}&hasta={hasta}">Descargar CSV</a>
  <button type="button" onclick="print()">Imprimir</button>
  <a href="/">Volver al registro</a>
</form>
<p class="tot">{n} registros &middot; Total: {total}</p>
<div style="overflow-x:auto"><table>
<colgroup><col class="c-f"><col class="c-h"><col class="c-f"><col class="c-h"><col class="c-n"><col class="c-hab"><col><col class="c-doc"><col><col><col><col><col><col><col class="c-val"><col></colgroup>
<thead><tr>
<th>Fecha</th><th>Ing.</th><th>Salida</th><th>Hora</th><th>Noc.</th><th>Hab.</th>
<th>Nombre</th><th>Documento</th><th>País</th><th>Canal</th><th>Código</th>
<th>Teléfono</th><th>Correo</th><th>Ciudad</th><th class="der">Valor</th><th>Notas</th>
</tr></thead><tbody>{filas}</tbody></table></div>
</body></html>"""


def reporte_html(q):
    filas = buscar(q)
    desde = q.get("desde", [""])[0]
    hasta = q.get("hasta", [""])[0]
    trs = []
    total = 0
    for r in filas:
        total += r["valor"] or 0
        doc = ((r["tipo_doc"] or "") + " " + (r["num_doc"] or "")).strip()
        celdas = [f_fecha(r["fecha_ing"]), r["hora_ing"] or "",
                  f_fecha(r["fecha_sal"]), r["hora_sal"] or "", noches(r),
                  r["habitacion"] or "", r["nombre"] or "", doc,
                  r["pais"] or "", r["canal"] or "", r["codigo_reserva"] or "",
                  r["telefono"] or "", r["correo"] or "", r["ciudad"] or "",
                  f_cop(r["valor"]), r["notas"] or ""]
        tds = "".join(f'<td class="der">{html.escape(str(c))}</td>'
                      if i == 14 else f"<td>{html.escape(str(c))}</td>"
                      for i, c in enumerate(celdas))
        trs.append("<tr>" + tds + "</tr>")
    return REPORTE_TPL.format(desde=html.escape(desde),
                              hasta=html.escape(hasta), n=len(filas),
                              total=f_cop(total), filas="\n".join(trs))


def reporte_csv(q):
    """Columnas con los nombres del libro original HUESPEDES."""
    salida = io.StringIO()
    w = csv.writer(salida)
    w.writerow(["FECHA", "HORA INGRESO", "FECHA SAL", "HORA SALIDA",
                "NOMBRES Y APELLIDOS", "DOCUMENTO", "FECHA NACIM-",
                "NACIONALIDAD", "RESERVA", "HABITACION",
                "CORREO ELECTRONICO", "TELEFONO", "DIRECCION", "VALOR",
                "NOTAS"])
    for r in buscar(q):
        doc = ((r["tipo_doc"] or "") + "." + (r["num_doc"] or "")).strip(".")
        reserva = ((r["canal"] or "") + " " + (r["codigo_reserva"] or "")).strip()
        w.writerow([f_fecha(r["fecha_ing"]), r["hora_ing"] or "",
                    f_fecha(r["fecha_sal"]), r["hora_sal"] or "",
                    r["nombre"] or "", doc, f_fecha(r["fecha_nac"]),
                    r["pais"] or "", reserva, r["habitacion"] or "",
                    r["correo"] or "", r["telefono"] or "", r["ciudad"] or "",
                    r["valor"] if r["valor"] is not None else "",
                    r["notas"] or ""])
    return "\ufeff" + salida.getvalue()


if __name__ == "__main__":
    conectar()
    print(f"Registro Casa Lili en http://localhost:{PUERTO}")
    print(f"Reporte en http://localhost:{PUERTO}/reporte")
    ThreadingHTTPServer(("0.0.0.0", PUERTO), App).serve_forever()
