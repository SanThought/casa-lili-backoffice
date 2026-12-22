# Casa Lili — Excel import and export

**Start here.** The read-only inspection is complete. Implementation and round-trip testing are pending. Begin with Phase 1 below. Update the checklist with evidence as work lands.

- Repository `SanThought/casa-lili-backoffice`, branch `feature/recepcion-local`, inspected at `1d8189f`.
- Application [recepcion/](recepcion/), deployed release reported as `v2.0.0-rc.1`. ASP.NET Core 10, Razor Pages, vanilla JS, SQLite, Windows Service.
- Eight rooms. Spanish-speaking reception staff use a Windows PC and an authenticated phone over Tailscale. Keep the workflow simple, responsive and entirely local.
- The owner will provide 3,000+ historical records already prepared in the reference format. No data-cleaning project is needed.

**Protect production.** Work with temporary databases and synthetic or anonymized fixtures. Set `LILI_DATA` and `LILI_BACKUP` to isolated temporary directories before running the app or CLI. Never use the installed service, live database, real mail configuration or production recovery key for development. Keep real guest data, uploads, exports, backups and secrets out of Git. Deployment is a separate operation.

## Goal and scope

Support Excel → application → Excel with exact preservation of the workbook's editable fields, identifiers, relationships and financial values. Keep the exported workbook usable independently in Excel. Preserve the existing channel and email importers and the detailed operational export. The five-sheet workbook has no payment ledger, commission, full status history or reporting marks. Continue to use encrypted SQLite snapshots for full recovery.

## Reference workbook

Use [datos/RESERVAS_mejorado.xlsx](datos/RESERVAS_mejorado.xlsx) unchanged. Its SHA-256 matches [datos/README.md](datos/README.md). The older replica is for historical context only.

| Sheet | Observed reference | Role |
| --- | --- | --- |
| Reservas | A1:S938 | One row per room stay. ID is the unique text key. Grupo connects multiple stays. Código reserva can repeat. |
| Huespedes | A1:L1605 | ID reserva joins to Reservas.ID. Keep every guest row, its position and its explicit titular flag. |
| Resumen | A1:F156 | Formula-based indicators, breakdowns by channel, month, nationality and room, quality checks and reconciliation. |
| Listas | A1:H32 | Dropdown sources for channels, rooms, yes/no, document types, nationalities and staff. |
| Control | A1:E2554 | Original source-row classifications and links to guest rows. Preserve provenance. |

The reference contains seven list validations, five conditional formatting ranges, frozen panes, filters, comments, styled headers and typed date, time, number and text cells. Formulas use fixed row limits of 3,000 and 5,000. The monthly breakdown spans December 2022 through November 2026. Size these ranges to actual data on export, including guest counts larger than the number of stays.

### Regression baseline

These checks describe the checked-in reference only. Compute expectations independently from input cells and compare with the summary. Cached Excel results alone do not prove recalculation.

| Check | Expected |
| --- | ---: |
| Unique stay IDs | 937 |
| Ungrouped stays plus distinct groups | 768 |
| Multi-room groups | 115 |
| Guest rows | 1,604 |
| Orphan guest rows | 0 |
| Nights | 1,329 |
| Recorded value in COP | 211,878,618.91 |
| Control rows excluding header | 2,553 |

Eight totals contain fractional pesos. Four booking codes each occur on two stays within a group. The sample also contains 71 blank amounts, 59 missing checkout dates, five stays without guest rows and some overlapping room nights. Test preservation and diagnostics without assuming these gaps exist in the prepared dataset. Never invent guests, amounts, dates, documents or payments.

## Existing implementation

- [Imports.cs](recepcion/Imports.cs) uses ExcelDataReader and a flexible draft parser. It can join the two data sheets, but falls back to ID for missing booking codes, skips unnamed guests, defaults missing document types and parses whole pesos. Use a dedicated reader for this format.
- [Domain.cs](recepcion/Domain.cs) defines Stay, Person, Payment, operational validation and the platform/reference key. [Store.cs](recepcion/Store.cs) stores stays with nested guests as JSON, with separate payments, nights, registry, marks, drafts and audit tables. Save opens its own transaction and reserves nights even for history. Avoid looping over Save for the bulk import.
- [Program.cs](recepcion/Program.cs) exposes administrator import and export routes. [Workers.cs](recepcion/Workers.cs) provides encrypted snapshots and restore verification. [desk.js](recepcion/wwwroot/desk.js) currently loads all stays via the desk summary and filters history in the browser.
- [Workbook.cs](recepcion/Workbook.cs) writes a three-sheet XLSX including Pagos using ZIP/XML. Keep its inline-text protection for user-entered content. [smoke.py](recepcion/tests/smoke.py) already exercises grouped guest reimport, leading zeros, backup and restore.

## Proposed mapping

Keep SQLite's internal numeric stay ID independent of the stable workbook text ID. The field names below are proposals. Preserve blank versus zero, original text and leading zeros. Use typed dates and local times without timezone shifts. Treat derived cells as formulas, never authoritative inputs.

| Reservas | Application |
| --- | --- |
| A ID | WorkbookId, unique and stable across exports |
| B Fecha ingreso, D Fecha salida | Start, End |
| C Hora ingreso, E Hora salida | EntryTime, ExitTime, separate from operational arrival and departure events |
| F Noches* | Formula using checkout minus check-in |
| G Habitación, H Canal | Room, Channel, preserve channel spelling |
| I Código reserva, J Grupo | Reference, GroupCode, independent of WorkbookId |
| K Titular | Holder, preserve independently from guest order |
| L Huéspedes* | Formula counting guest rows by ID |
| M Valor total (COP) | Nullable exact Total, preserve fractional pesos |
| N Valor por noche* | Formula dividing total by positive nights |
| O Factura electrónica (Sí/No), P Nº factura, Q Empresa (factura) | ElectronicInvoice, InvoiceNumber as text, InvoiceCompany |
| R Recibió, S Notas | ReceivedBy, Note |

| Huespedes | Application |
| --- | --- |
| A ID reserva | Parent WorkbookId |
| B Nombre completo, C Tipo doc, D Nº documento | Name, DocType, Doc as text |
| E Fecha nacimiento, F Nacionalidad, G Ciudad/país de origen | Birth, Nationality, Origin |
| H Correo, I Teléfono, J Titular (Sí/No) | Email, Phone as text, IsHolder |
| K Visitas* | Formula counting occurrences of the same name, never a guest identity key |
| L Notas | Guest Note |

Use decimal arithmetic for workbook amounts and reconciliation. If storing amounts in relational integer columns, use explicit units and a tested migration. Existing JSON totals and payment values are whole pesos. Preserve their meaning and avoid rescaling existing payments. Keep historical reservation values separate from cash collected.

## Implementation sequence

### Phase 1 — Contract and regression tests

- [ ] Add a read-only reference test under [recepcion/tests/](recepcion/tests/) that verifies the baseline, joins, source types, all mapped fields and formula columns. Start with counts and exact COP totals.
- [ ] Implement the dedicated reader with typed values, source sheet and row numbers for diagnostics. Preserve all input rows and distinguish blanks from explicit values. Keep input size and decompression limits.
- [ ] Test multi-room groups, repeated codes, leading zeros, fractional amounts, missing optional fields and absent or stale formula caches. Verify no changes to the reference file.

### Phase 2 — Identity and persistence

- [ ] Add backward-compatible historical fields and enforce unique workbook IDs in SQLite. Allocate stable, collision-free IDs for application-created stays. Preserve guest order and Control row links.
- [ ] Keep existing platform duplicate protection for operational bookings. Scope historical identity separately so legitimate repeated references survive. Check consumers such as Store.Inbox that assume unique platform keys.
- [ ] Preserve imported Listas options and Control provenance. Define how application-created rows appear in reconciliation without fabricating original row numbers.
- [ ] Verify an upgrade using an isolated database containing existing stays, payments, drafts and active room nights. Confirm existing records retain their values and behavior.

### Phase 3 — Administrator preview and atomic import

- [ ] Add **Importar historial de Casa Lili → Revisar archivo → Importar N reservas** with **Cancelar**. Show stays, guests, new records, unchanged records, conflicts, errors and exact COP total. Give actionable Spanish messages with sheet and row. Avoid thousands of individual drafts.
- [ ] Validate structure, IDs, joins, dates, room numbers, holder flags and amounts. Preserve safe historical blanks with warnings. Block ambiguous or invalid relationships. Flag active or future stays for separate review.
- [ ] Skip identical records by stable ID and mapped content. Block duplicate IDs within the file, orphan guests and changed records under an existing ID. Surface possible matches with older local stays for review. Never silently overwrite or merge.
- [ ] Keep preview free of database writes. Bind confirmation to the reviewed file and administrator. Create an encrypted snapshot before writing and abort on backup failure. Recheck conflicts inside a single SQLite transaction, insert the batch, audit it, reconcile counts and totals, then commit. Roll back the whole batch on any failure.
- [ ] Import completed history as read-only history. Keep it out of availability, cleaning, arrival and departure events, payments, registry numbers and pending reports. Test cancellation, stale previews, concurrent changes, injected failure and repeat import.

### Phase 4 — Five-sheet export and round trip

- [ ] Embed a sanitized empty template derived from the reference. Remove sample data, stale formula caches and sample-specific labels. Avoid packaging real uploads. Prefer existing ZIP/XML support and ExcelDataReader. No Office installation or cloud service should be needed on the server.
- [ ] Populate typed cells from a consistent SQLite snapshot. Write user input as literal text. Preserve styles, comments, panes, filters, validation and conditional formatting. Extend formulas, lookup lists, filter names, monthly sections and dependent totals to cover all rows and dates.
- [ ] Keep Control links aligned with exported guest positions. Distinguish original-source reconciliation from new application records. Request full recalculation on opening and avoid stale cached values.
- [ ] Offer **Libro de reservas Excel** alongside the existing detailed operational export. Define how cancelled and future records are represented before including them in revenue summaries, since the reference lacks a status column.
- [ ] Run reference → temporary SQLite A → Excel → temporary SQLite B. Compare every mapped field, guest relationship, group, blank, identifier and amount. Reimport into A must add zero records. Test more than 3,000 stays and 5,000 guests, including dates outside the original span.

### Phase 5 — Performance and release checks

- [ ] Measure desktop and phone behavior with the larger dataset. Keep full history out of routine dashboard responses, paginate history search and move relevant report aggregates to the server. Preserve existing reporting semantics.
- [ ] Run existing smoke tests and new round-trip tests in isolation. Verify backup recovery to a separate file. Open the export in desktop Excel on Windows, recalculate, edit representative inputs, check dropdowns and summaries, save and reopen without repair warnings.
- [ ] Document the Spanish workflow and rollback procedure. Rehearse on a disposable database copy before any separately authorized production rollout. A transaction rollback covers failures before commit. Restoring a snapshot after commit requires protecting later reception activity.

## Next session

Read this plan and check the current branch and working tree. Start with Phase 1 against the checked-in reference. Record the test commands, results, unresolved decisions and next unchecked item here. Do not deploy or import into production as part of development.
