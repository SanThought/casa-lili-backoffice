# Casa Lili room board

One page, 8 slots. Per slot: guest name(s) and price. One shared password, no roles. Every change is written to a time-stamped log that the page cannot edit or delete.

| Slot | Beds |
|---|---|
| Suite | 1 queen bed |
| Mixed 1, Mixed 2 | 1 single + 1 double bed |
| Double 1, 2, 3 | 1 double bed |
| Emergency 1, 2 | 1 double bed, emergencies only (dashed card, tagged) |

## What it is

- `index.html`: the whole page. Plain HTML, CSS and JavaScript, no libraries, no build.
- `server.ps1`: a small web server written in PowerShell. It keeps the password, the slots and the log, so they are real and shared by every device that opens the page.

Why a backend at all: a page on its own can only store data inside one browser, and a password check in the page can be bypassed by anyone. A server fixes both. Why PowerShell: it is already part of Windows, so there is nothing to install. No Java, no Python, no database.

## Start it (reception PC)

1. Copy this folder to the PC (for example `C:\casa-lili-board`).
2. Double-click `run.bat`. Leave the window open.
3. Open http://localhost:8080 . The first visit asks you to choose the password (8+ characters).

For phones and other PCs on the hotel network, double-click `setup-network.bat` once (it asks for administrator permission). It allows port 8080 on the private network. Then open `http://<reception-PC-name-or-IP>:8080` from the other device. Run `ipconfig` on the PC to see its IP.

To start it automatically with Windows: press Win+R, type `shell:startup`, and put a shortcut to `run.bat` there.

## Where the data is

Folder `data/` next to the script:

- `slots.json`: the current guest and price for each slot.
- `edit-log.jsonl`: the log, one line per changed field: time (Bogota), room, field, old value, new value.
- `password.txt`: salted hash of the password, not the password.

Back up by copying `data/`. Delete `data/` to start over.

## What the log guarantees, and what it does not

- The page and the server only ever add to the log. A save with no change writes nothing. Clearing a slot is logged as a change to empty.
- Each log line includes a hash of the previous line. If someone edits or removes a line in the file, the server prints a red warning at the next start.
- Someone with access to the PC's files can still change `data/` directly. The hash chain makes that detectable, not impossible, and anyone who can rewrite the whole file can rebuild the chain. Keep the PC account and the folder for staff-only use.
- Times come from the PC's clock.
- Logins and password setup are not logged.

## Honest limits

- The password and the page travel over plain HTTP on the local network (no HTTPS). Use it on the hotel's own network, not over the internet. Do not forward the port from the router.
- Password is a gate, not a user system: everyone with the password is the same user, so the log says what changed and when, not who.
- 5 wrong passwords in a row lock logins for one minute. Sessions last 12 hours and reset when the server restarts.
- Forgot the password: close the server, delete `data/password.txt`, start it, choose a new one. Slots and log stay.
- This page cannot be hosted on a separate static site (GitHub Pages and similar): it needs the PowerShell server next to it, and an https page cannot talk to an http server on the local network.
- Prices are whole pesos (COP). `250.000` and `250000` both work.
- No dates or availability, just what is noted for each slot now.
- Tested here with PowerShell 7 on Linux (login, edit, log, restart, tamper warning, browser view). Not yet run on the reception PC's Windows PowerShell 5.1. The two `.bat` files and the network setup are the least tested part.
