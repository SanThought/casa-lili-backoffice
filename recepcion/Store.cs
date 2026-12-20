using static Desk;

public sealed class Store(string dir)
{
    public readonly string Root = dir;
    public string PathDb => Path.Combine(Root, "hotel.db");
    public SqliteConnection Open()
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = PathDb, ForeignKeys = true, DefaultTimeout = 8 }.ToString());
        db.Open(); return db;
    }
    public void Init()
    {
        Directory.CreateDirectory(Root);
        using var db = Open();
        db.Execute("""
        PRAGMA journal_mode=WAL;
        CREATE TABLE IF NOT EXISTS staff(username TEXT PRIMARY KEY COLLATE NOCASE,hash TEXT,role TEXT,stamp TEXT);
        CREATE TABLE IF NOT EXISTS stays(id INTEGER PRIMARY KEY, external TEXT, payload TEXT NOT NULL);
        CREATE UNIQUE INDEX IF NOT EXISTS external_key ON stays(external) WHERE external<>'';
        CREATE TABLE IF NOT EXISTS nights(room INTEGER,night TEXT,stayId INTEGER REFERENCES stays,PRIMARY KEY(room,night));
        CREATE TABLE IF NOT EXISTS cleaning(room INTEGER PRIMARY KEY);
        CREATE TABLE IF NOT EXISTS registry(id INTEGER PRIMARY KEY AUTOINCREMENT,stayId INTEGER REFERENCES stays);
        CREATE TABLE IF NOT EXISTS payments(id INTEGER PRIMARY KEY,stayId INTEGER REFERENCES stays,amount INTEGER,method TEXT,at TEXT,actor TEXT);
        CREATE TABLE IF NOT EXISTS marks(stayId INTEGER REFERENCES stays,kind TEXT,at TEXT,actor TEXT,PRIMARY KEY(stayId,kind));
        CREATE TABLE IF NOT EXISTS drafts(id INTEGER PRIMARY KEY, fingerprint TEXT UNIQUE,origin TEXT, warning TEXT, payload TEXT,created TEXT,state TEXT);
        CREATE TABLE IF NOT EXISTS changes(id INTEGER PRIMARY KEY,actor TEXT,action TEXT,stayId INTEGER,at TEXT);
        CREATE TABLE IF NOT EXISTS mailSeen(uid TEXT PRIMARY KEY);
        """);
    }
    public static void Log(SqliteConnection db, SqliteTransaction tx, string actor, string action, long stayId = 0) =>
        db.Execute("INSERT INTO changes(actor,action,stayId,at) VALUES(@actor,@action,@stayId,@at)", new { actor, action, stayId, at = Now }, tx);
    public static Stay Read(string s) => JsonSerializer.Deserialize<Stay>(s, Json)!;
    public static Stay Get(SqliteConnection db, long id, SqliteTransaction? tx = null) =>
        Read(db.QuerySingleOrDefault<string>("SELECT payload FROM stays WHERE id=@id", new { id }, tx) ?? throw new Problem("No se encontró la reserva."));
    public static IEnumerable<Stay> All(SqliteConnection db) => db.Query<string>("SELECT payload FROM stays ORDER BY id DESC").Select(Read);
    public static IEnumerable<Payment> Payments(SqliteConnection db) => db.Query<Payment>("SELECT * FROM payments");
    public static IEnumerable<Mark> Marks(SqliteConnection db) => db.Query<Mark>("SELECT * FROM marks");
    public object Summary()
    {
        using var db = Open();
        return new
        {
            today = Today,
            rooms = Rooms,
            cleaning = db.Query<long>("SELECT room FROM cleaning"),
            stays = All(db).Select(s => new
            {
                s.Id,
                s.Room,
                s.Status,
                s.Version,
                s.Start,
                s.End,
                s.Arrival,
                s.Departure,
                s.Total,
                s.Channel,
                s.Source,
                s.Reference,
                s.Commission,
                names = s.Guests.Select(g => g.Name),
                foreign = s.Guests.Any(g => g.Foreign)
            }).ToList(),
            payments = Payments(db),
            marks = Marks(db),
            pending = db.ExecuteScalar<long>("SELECT COUNT(*) FROM drafts WHERE state='pending'")
        };
    }
    public object Inbox()
    {
        using var db = Open();
        var keys = All(db).Where(s => Key(s) != "").ToDictionary(Key, s => s.Id);
        return db.Query<Draft>("SELECT id,origin,warning,payload,created,state FROM drafts WHERE state='pending' ORDER BY id LIMIT 200")
            .Select(d => { var s = Read(d.Payload); return new { d.Id, d.Origin, d.Warning, d.Created, stay = s, match = keys.GetValueOrDefault(Key(s)) }; }).ToArray();
    }
    public int Stage(IEnumerable<Proposal> input, string actor, string? uid = null)
    {
        using var db = Open(); using var tx = db.BeginTransaction();
        int count = 0;
        foreach (var p in input)
        {
            var payload = JsonSerializer.Serialize(p.Data, Json);
            var fp = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
            count += db.Execute("""
              INSERT OR IGNORE INTO drafts(fingerprint,origin,warning,payload,created,state)
              VALUES(@fp,@Origin,@Warning,@payload,@at,'pending')
              """, new { fp, p.Origin, p.Warning, payload, at = Now }, tx);
        }
        if (uid != null) db.Execute("INSERT OR IGNORE INTO mailSeen VALUES(@uid)", new { uid }, tx);
        if (count > 0) Log(db, tx, actor, "Importación: " + count);
        tx.Commit(); return count;
    }
    public void Operation(string op, long id, string actor)
    {
        using var db = Open(); using var tx = db.BeginTransaction();
        if (op == "clean") db.Execute("DELETE FROM cleaning WHERE room=@id", new { id }, tx);
        else if (op == "ignore") db.Execute("UPDATE drafts SET state='ignored',payload='{}' WHERE id=@id", new { id }, tx);
        else
        {
            var s = Get(db, id, tx);
            Require(op == "TRA" && s.Status is "active" or "closed" || (op == "Entrada" || op == "Salida" && s.Status == "closed") && s.Guests.Any(x => x.Foreign) && s.Status is "active" or "closed", "Reporte no aplicable.");
            db.Execute("INSERT OR IGNORE INTO marks VALUES(@id,@op,@at,@actor)", new { id, op, at = Now, actor }, tx);
        }
        Log(db, tx, actor, op, op is "clean" or "ignore" ? 0 : id);
        tx.Commit();
    }
    public Stay Save(Entry input, string actor, bool admin)
    {
        var s = input.Stay;
        Require(s.Id >= 0, "Registro inválido.");
        using var db = Open(); using var tx = db.BeginTransaction();
        var old = s.Id == 0 ? null : Get(db, s.Id, tx);
        Require((old?.Version ?? 0) == s.Version, "Otra persona ya cambió esta reserva. Vuelve a abrirla.");
        Require(old?.Status switch
        {
            null => s.Status is "reserved" or "active" || admin && input.History && s.Status == "history",
            "reserved" => s.Status is "reserved" or "active" or "cancelled",
            "active" => s.Status is "active" or "closed",
            "closed" => s.Status == "closed",
            _ => false
        }, "Este cambio de estado no está permitido.");
        if (input.Draft > 0)
        {
            Require(admin, "Solo administración puede importar.");
            Require(db.Execute("UPDATE drafts SET state='accepted',payload='{}' WHERE id=@Draft AND state='pending'", new { input.Draft }, tx) == 1, "Este elemento ya fue revisado.");
            s.Imported = Now;
        }
        else s.Imported = old?.Imported ?? "";
        s.Platform = string.IsNullOrWhiteSpace(s.Platform) ? s.Channel : s.Platform;
        s.Reference = (s.Reference ?? "").Trim();
        s.Arrival = old?.Arrival ?? "";
        s.Departure = old?.Departure ?? "";
        if (s.Status == "active" && old?.Status != "active") s.Arrival = Now;
        if (s.Status == "closed" && old?.Status == "active") s.Departure = Now;
        Check(s);
        Require(old?.Status is not ("active" or "closed") || old.Room == s.Room && old.Start == s.Start, "No se puede mover una llegada confirmada.");
        var external = Key(s);
        Require(external == "" || db.ExecuteScalar<int>("SELECT count(*) FROM stays WHERE external=@external AND id<>@Id", new { external, s.Id }, tx) == 0, "Referencia repetida. Actualiza la reserva existente.");
        if (s.Id == 0) s.Id = db.ExecuteScalar<long>("INSERT INTO stays(external,payload) VALUES('','{}'); SELECT last_insert_rowid();", transaction: tx);
        s.Version++;
        if (s.Status == "active")
        {
            Require(db.ExecuteScalar<int>("SELECT COUNT(*) FROM cleaning WHERE room=@Room", new { s.Room }, tx) == 0, "Confirma primero que la habitación está limpia.");
            Require(db.ExecuteScalar<int>("SELECT COUNT(*) FROM stays WHERE id<>@Id AND json_extract(payload,'$.status')='active' AND json_extract(payload,'$.room')=@Room", new { s.Id, s.Room }, tx) == 0, "Todavía hay huéspedes en la habitación.");
        }
        if (s.Status == "closed" && old?.Status == "active")
            db.Execute("INSERT OR IGNORE INTO cleaning VALUES(@Room)", new { s.Room }, tx);
        db.Execute("DELETE FROM nights WHERE stayId=@Id", new { s.Id }, tx);
        if (s.Status != "cancelled")
        {
            var until = s.Status == "closed" ? s.Departure[..10] : s.End;
            for (var d = DateOnly.Parse(s.Start); d < DateOnly.Parse(until); d = d.AddDays(1))
            {
                var night = d.ToString("yyyy-MM-dd");
                Require(db.Execute("INSERT OR IGNORE INTO nights VALUES(@Room,@night,@Id)", new { s.Room, night, s.Id }, tx) == 1,
                    $"La habitación {s.Room} ya está reservada para la noche del {d:dd/MM/yyyy}.");
            }
        }
        foreach (var g in s.Guests)
        {
            g.Registry = old?.Guests.Find(o => o.Registry == g.Registry && g.Registry > 0)?.Registry ?? 0;
            if (s.Status is "active" or "closed" && g.Foreign && g.Registry == 0)
                g.Registry = db.ExecuteScalar<long>("INSERT INTO registry(stayId) VALUES(@Id); SELECT last_insert_rowid()", new { s.Id }, tx);
        }
        Require(s.Guests.Where(x => x.Registry > 0).GroupBy(x => x.Registry).All(g => g.Count() == 1), "Consecutivo repetido.");
        if (input.Payment != 0) db.Execute("DELETE FROM marks WHERE stayId=@Id AND kind=\'TRA\'", new { s.Id }, tx);
        if (old != null && (JsonSerializer.Serialize(old.Guests) != JsonSerializer.Serialize(s.Guests) || old.Total != s.Total || old.End != s.End || old.Purpose != s.Purpose))
            db.Execute("DELETE FROM marks WHERE stayId=@Id", new { s.Id }, tx);
        if (input.Payment != 0)
        {
            Require(s.Status != "history", "Registra los pagos históricos por separado.");
            Require(input.Payment is >= -99999999999 and <= 99999999999 && (input.Payment > 0 || admin) && !string.IsNullOrWhiteSpace(input.Method), "Revisa el pago. Solo administración puede registrar devoluciones.");
            var paid = db.ExecuteScalar<long>("SELECT COALESCE(SUM(amount),0) FROM payments WHERE stayId=@Id", new { s.Id }, tx);
            Require(paid + input.Payment >= 0, "La devolución supera los pagos.");
            db.Execute("INSERT INTO payments(stayId,amount,method,at,actor) VALUES(@Id,@Payment,@Method,@at,@actor)", new { s.Id, input.Payment, input.Method, at = Now, actor }, tx);
        }
        db.Execute("UPDATE stays SET external=@external,payload=@payload WHERE id=@Id", new { s.Id, external, payload = JsonSerializer.Serialize(s, Json) }, tx);
        Log(db, tx, actor, s.Status + " v" + s.Version + (input.Draft > 0 ? " · importación" : ""), s.Id);
        tx.Commit(); return s;
    }
}
