# Casa Lili: calendario de reservas

One web page (Spanish, works on desktop, Android and iPhone browsers) plus a small PowerShell server for the reception PC. Nothing to install.

## Use

1. Double-click `run.bat`. Leave the window open.
2. Open http://localhost:8080 . First visit: choose the password (8+ characters).
3. Tap a free night, optionally tap a second night in the same room to pick several nights, then **Reservar**. Or use **+ Nueva reserva**.
4. Each booking: room, first and last night, name, price (required, total or per night), optional note. Tap a booking to edit or delete it.

Rooms: 1 Suite, 2 Doble, 3 Doble, 4 Mixta, 5 Doble (2nd floor); 6 Doble (1st floor, only if full), 7 Mixta (1st), 8 Doble (1st, only if the other 7 are full). Rooms 6 and 8 show a warning, not a block, when other rooms are still free on those nights.

Nights: a booking from the night of the 10th to the night of the 12th is 3 nights and leaves on the 13th. Another guest can arrive in that room on the 13th. A room cannot be double-booked: the server refuses overlaps.

## Phones and other PCs on the hotel network

Run `setup-network.bat` once (asks for administrator permission), then open `http://<PC name or IP>:8080` on the phone. Only on a trusted private network. Do not forward the port from the router.

To listen on this PC only (for example behind a tunnel on the same PC): set `HOTEL_BIND=localhost` before starting. `HOTEL_PORT` changes the port (default 8080, same as the Java back-office, so stop one before starting the other).

## Where the data is

Folder `datos/` next to the script: `bookings.json` (current bookings), `edit-log.jsonl` (every creation, change and deletion with Bogota time, old and new value), `password.txt` (salted hash). Back up by copying `datos/` while the server is stopped. Delete `datos/` to start over.

## What the log does and does not guarantee

- Append-only, hash-chained. If someone edits or removes a line in the file, the server prints a red warning at the next start.
- It records what and when, not who: one shared password.
- Plain HTTP on the local network. Password and names are not encrypted in transit.
- Whoever can read the PC's files can change `datos/`.

## Not included

No integration with the Excel workbook or the back-office program. No guest documents, only name, price and note.

## Upgrading from the older 8-slot board

The new board uses its own folder `datos/` and never reads or changes the old `data/` folder (`slots.json`, old log, old password). Old slot data is NOT converted: slots had no dates, so there is nothing to map to nights. If the old board was used with real entries, copy `data/` somewhere safe before deleting anything. The new board asks for a new password on first start.
