# Casa Lili - Back office (prototype)

Local-first check-in + export prototype for the hotel. Angular frontend, Spring
Boot backend, one tiny SQLite file that lives on your machine. No cloud, no
accounts, no external service. All seeded data is fake (names start with FAKE).

## Run it

You need a JDK 21+ (`java -version`). Get the runnable jar from the
[latest release](../../releases/latest): download the four
`casa-lili-backoffice.jar.part-00..03` files plus `reassemble.sh` into one
folder, then:

    bash reassemble.sh          # joins the parts and verifies the SHA-256
    java -jar casa-lili-backoffice.jar

(On Windows use Git Bash for reassemble.sh, or:
`copy /b casa-lili-backoffice.jar.part-00+casa-lili-backoffice.jar.part-01+casa-lili-backoffice.jar.part-02+casa-lili-backoffice.jar.part-03 casa-lili-backoffice.jar`
and check the hash in `casa-lili-backoffice.jar.sha256.txt`.)

Open http://localhost:8080 - the UI is served by the jar itself. On first run
it creates `casalili.db` in whatever folder you start it from. That file is the
whole database; copy it to back it up, delete it to start over (fake guests get
re-seeded on an empty database).

It binds to 127.0.0.1 only: nothing else on your network can reach it.
To change the port: `java -jar casa-lili-backoffice.jar --server.port=9090`

## Build from source (instead of using the release jar)

Backend (needs JDK 21+ and Maven):

    cd backend && mvn package -DskipTests    # produces backend/target/casa-lili-backoffice.jar

Frontend (needs Node 20+):

    cd frontend && npm install && npx ng build --configuration production
    rm -rf ../backend/src/main/resources/static
    cp -r dist/frontend/browser/* ../backend/src/main/resources/static/
    cd ../backend && mvn package -DskipTests   # rebundle jar with the UI inside

Dev mode with hot reload: run the jar, then `cd frontend && npx ng serve`.
Angular dev server is on :4200; the backend allows CORS from localhost:4200.

## What it does

- Check-in: per group email + phone; arrival defaults to now, arrival and
  departure editable; per guest full name, document type (CC first, default),
  ID number; add/remove guests.
- Stays: list, delete.
- Export (two ways, same cards):
  - In-app: per guest, one SIRE card and one TRA card; click any field to copy
    it and paste into the portal by hand.
  - Files: "Download stay HTML" saves one self-contained file per stay
    (casa-lili-stay-N-export.html); each guest's "Download HTML" saves one
    file per guest (casa-lili-stay-N-guest-M-export.html). Both contain the
    same cards with working one-click copy buttons (clipboard API with a
    select-and-copy fallback, so they work opened straight from disk), no
    external assets, open in any browser.
  Greyed rows in both are portal fields this lean record does not collect yet
  (e.g. nationality, birth date) - explicit gaps, not hidden claims.

## Honest limits

- Prototype, not production: no auth, minimal validation. Loopback-only by
  default; do not put real guest data in until we harden it.
- The SIRE/TRA card field lists are placeholders for layout, not verified
  against the current portals. We confirm the real field order on the live
  portals before trusting them.
- No automated portal submission, by design.
- Monthly TRA Excel export: out of scope for now.

## Layout

    backend/   Spring Boot 3, Java 21, SQLite via JPA (Hibernate community dialect)
    frontend/  Angular 20, standalone components, plain CSS
