# Casa Lili room board

One page with the hotel's 8 slots. For each slot you note the guest name(s) and the price. Every change goes into a time-stamped log that cannot be edited or deleted from the app.

## Slots

| Slot | Beds |
|---|---|
| Suite | 1 queen bed |
| Mixed 1, Mixed 2 | 1 single + 1 double bed |
| Double 1, 2, 3 | 1 double bed |
| Emergency 1, 2 | 1 double bed, only used in emergencies (dashed card, tagged) |

## Run it

Needs Java 11 or newer (the hotel PC's Java 21 is fine). No build step.

    sh run.sh        # Linux / macOS / Git Bash
    run.bat          # Windows (double-click)

First run downloads the SQLite driver (13 MB, checksum verified), then open http://localhost:8080. On the first visit you choose the password (8+ characters). After that everyone uses the same password: no roles.

Data lives in `hotel.db` next to the program. Copy that one file to back up. Delete it to start over (this also removes the password and the log).

Settings, as environment variables: `HOTEL_PORT` (default 8080), `HOTEL_HOST` (default 127.0.0.1, this PC only; set `0.0.0.0` to let other devices on the network in, but there is no HTTPS, so use it only on a trusted network), `HOTEL_DIR` (where `hotel.db` and `index.html` live).

## What the log records

Each changed field writes one row: time (Bogota time, with offset), room, field (guests or price), old value, new value. Saving without changing anything writes nothing. Clearing a slot is logged as an edit to empty. The database itself rejects UPDATE and DELETE on the log table.

Not logged: logins, and the password setting.

## Honest limits

- Prototype. Password is stored salted with PBKDF2; wrong password 5 times locks logins for a minute. Sessions last 12 hours and live in memory (restart logs everyone out).
- Prices are whole pesos (COP). Typing 250.000 or 250000 both work.
- Slots are a fixed list in `HotelBoard.java`. No dates, no calendar, no availability: a slot is just "what we note for it right now".
- Anyone with the file system can edit `hotel.db` directly and bypass the log. It is a record of edits made through the app, not a tamper-proof ledger.
- Forgot the password: stop the app, then run `sqlite3 hotel.db "delete from setting where k='pw'"`, start it, and choose a new one. The log stays.
- Tested on Java 11 on Linux. Not yet tested on the hotel's Windows PC.
- Not connected to the check-in prototype in the repo root.
