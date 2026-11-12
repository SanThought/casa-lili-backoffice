import com.sun.net.httpserver.*;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.security.*;
import java.security.spec.KeySpec;
import java.sql.*;
import java.time.*;
import java.time.format.DateTimeFormatter;
import java.util.*;
import java.util.concurrent.ConcurrentHashMap;
import javax.crypto.SecretKeyFactory;
import javax.crypto.spec.PBEKeySpec;

/** Casa Lili room board: 8 slots, one password, guest + price per slot, edit log. */
public class HotelBoard {
    static final ZoneId TZ = ZoneId.of("America/Bogota");
    static final String[][] SLOTS = {
        // id, label, kind, beds
        {"1", "Suite", "suite", "1 queen bed"},
        {"2", "Mixed 1", "mixed", "1 single + 1 double bed"},
        {"3", "Mixed 2", "mixed", "1 single + 1 double bed"},
        {"4", "Double 1", "double", "1 double bed"},
        {"5", "Double 2", "double", "1 double bed"},
        {"6", "Double 3", "double", "1 double bed"},
        {"7", "Emergency 1", "emergency", "1 double bed, only for emergencies"},
        {"8", "Emergency 2", "emergency", "1 double bed, only for emergencies"},
    };
    static Connection db;
    static final Map<String, Long> sessions = new ConcurrentHashMap<>();
    static final long SESSION_MS = 12L * 3600 * 1000;
    static final SecureRandom RNG = new SecureRandom();
    static int failures = 0;
    static long lockedUntil = 0;
    static Path htmlFile;

    public static void main(String[] args) throws Exception {
        String host = env("HOTEL_HOST", "127.0.0.1");
        int port = Integer.parseInt(env("HOTEL_PORT", "8080"));
        Path dir = Paths.get(env("HOTEL_DIR", ".")).toAbsolutePath();
        htmlFile = dir.resolve("index.html");
        db = DriverManager.getConnection("jdbc:sqlite:" + dir.resolve("hotel.db"));
        initDb();
        HttpServer s = HttpServer.create(new InetSocketAddress(host, port), 0);
        s.createContext("/", HotelBoard::route);
        s.start();
        System.out.println("Casa Lili room board on http://" + host + ":" + port + "  (db: " + dir.resolve("hotel.db") + ")");
    }

    static String env(String k, String d) { String v = System.getenv(k); return v == null || v.isEmpty() ? d : v; }

    static synchronized void initDb() throws SQLException {
        try (Statement st = db.createStatement()) {
            st.execute("CREATE TABLE IF NOT EXISTS slot(id INTEGER PRIMARY KEY, label TEXT NOT NULL, kind TEXT NOT NULL, beds TEXT NOT NULL, guests TEXT NOT NULL DEFAULT '', price INTEGER, updated_at TEXT)");
            st.execute("CREATE TABLE IF NOT EXISTS edit_log(id INTEGER PRIMARY KEY AUTOINCREMENT, at TEXT NOT NULL, slot_id INTEGER NOT NULL, slot_label TEXT NOT NULL, field TEXT NOT NULL, old_value TEXT NOT NULL, new_value TEXT NOT NULL)");
            st.execute("CREATE TABLE IF NOT EXISTS setting(k TEXT PRIMARY KEY, v TEXT NOT NULL)");
            // the log is append-only: block UPDATE and DELETE at the database level
            st.execute("CREATE TRIGGER IF NOT EXISTS log_no_update BEFORE UPDATE ON edit_log BEGIN SELECT RAISE(ABORT,'log is append-only'); END");
            st.execute("CREATE TRIGGER IF NOT EXISTS log_no_delete BEFORE DELETE ON edit_log BEGIN SELECT RAISE(ABORT,'log is append-only'); END");
        }
        try (PreparedStatement p = db.prepareStatement("INSERT OR IGNORE INTO slot(id,label,kind,beds) VALUES(?,?,?,?)")) {
            for (String[] r : SLOTS) { p.setInt(1, Integer.parseInt(r[0])); p.setString(2, r[1]); p.setString(3, r[2]); p.setString(4, r[3]); p.executeUpdate(); }
        }
    }

    // ---------- password ----------
    static byte[] hash(String pw, byte[] salt) throws Exception {
        KeySpec spec = new PBEKeySpec(pw.toCharArray(), salt, 120000, 256);
        return SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256").generateSecret(spec).getEncoded();
    }
    static String hex(byte[] b) { StringBuilder sb = new StringBuilder(); for (byte x : b) sb.append(String.format("%02x", x)); return sb.toString(); }
    static byte[] unhex(String s) { byte[] b = new byte[s.length() / 2]; for (int i = 0; i < b.length; i++) b[i] = (byte) Integer.parseInt(s.substring(2 * i, 2 * i + 2), 16); return b; }
    static synchronized String setting(String k) throws SQLException {
        try (PreparedStatement p = db.prepareStatement("SELECT v FROM setting WHERE k=?")) { p.setString(1, k); ResultSet r = p.executeQuery(); return r.next() ? r.getString(1) : null; }
    }
    static synchronized void putSetting(String k, String v) throws SQLException {
        try (PreparedStatement p = db.prepareStatement("INSERT OR REPLACE INTO setting(k,v) VALUES(?,?)")) { p.setString(1, k); p.setString(2, v); p.executeUpdate(); }
    }
    static void storePassword(String pw) throws Exception {
        byte[] salt = new byte[16]; RNG.nextBytes(salt);
        putSetting("pw", hex(salt) + ":" + hex(hash(pw, salt)));
    }
    static boolean checkPassword(String pw) throws Exception {
        String st = setting("pw"); if (st == null) return false;
        String[] a = st.split(":");
        return MessageDigest.isEqual(unhex(a[1]), hash(pw, unhex(a[0])));
    }

    // ---------- http ----------
    static void route(HttpExchange x) throws IOException {
        try {
            String path = x.getRequestURI().getPath(), m = x.getRequestMethod();
            if (path.equals("/") && m.equals("GET")) { page(x); return; }
            if (!path.startsWith("/api/")) { send(x, 404, "text/plain", "not found"); return; }
            // CSRF guard on top of SameSite=Strict
            if (!m.equals("GET") && !"1".equals(x.getRequestHeaders().getFirst("X-Board"))) { send(x, 403, "application/json", "{\"error\":\"forbidden\"}"); return; }
            Map<String, String> f = m.equals("GET") ? Map.of() : form(x);
            if (path.equals("/api/status") && m.equals("GET")) {
                send(x, 200, "application/json", "{\"configured\":" + (setting("pw") != null) + ",\"loggedIn\":" + (session(x) != null) + "}"); return;
            }
            if (path.equals("/api/setup") && m.equals("POST")) {
                String pw = f.getOrDefault("password", "");
                synchronized (HotelBoard.class) {
                    if (setting("pw") != null) { send(x, 409, "application/json", "{\"error\":\"password already set\"}"); return; }
                    if (pw.length() < 8) { send(x, 400, "application/json", "{\"error\":\"use at least 8 characters\"}"); return; }
                    storePassword(pw);
                }
                login(x); return;
            }
            if (path.equals("/api/login") && m.equals("POST")) {
                synchronized (HotelBoard.class) {
                    if (System.currentTimeMillis() < lockedUntil) { send(x, 429, "application/json", "{\"error\":\"too many attempts, wait a minute\"}"); return; }
                    if (!checkPassword(f.getOrDefault("password", ""))) {
                        if (++failures >= 5) { lockedUntil = System.currentTimeMillis() + 60000; failures = 0; }
                        send(x, 401, "application/json", "{\"error\":\"wrong password\"}"); return;
                    }
                    failures = 0;
                }
                login(x); return;
            }
            if (path.equals("/api/logout") && m.equals("POST")) {
                String t = session(x); if (t != null) sessions.remove(t);
                x.getResponseHeaders().add("Set-Cookie", "sid=; Path=/; Max-Age=0; HttpOnly; SameSite=Strict");
                send(x, 200, "application/json", "{}"); return;
            }
            if (session(x) == null) { send(x, 401, "application/json", "{\"error\":\"login required\"}"); return; }
            if (path.equals("/api/slots") && m.equals("GET")) { send(x, 200, "application/json", slotsJson()); return; }
            if (path.startsWith("/api/slots/") && m.equals("PUT")) { editSlot(x, path.substring(11), f); return; }
            if (path.equals("/api/log") && m.equals("GET")) { send(x, 200, "application/json", logJson(x.getRequestURI().getQuery())); return; }
            send(x, 404, "application/json", "{\"error\":\"not found\"}");
        } catch (Exception e) {
            e.printStackTrace();
            send(x, 500, "application/json", "{\"error\":\"server error\"}");
        }
    }

    static void page(HttpExchange x) throws IOException {
        byte[] b = Files.readAllBytes(htmlFile);
        x.getResponseHeaders().add("Content-Security-Policy", "default-src 'self'; style-src 'unsafe-inline'; script-src 'unsafe-inline'");
        x.getResponseHeaders().add("Cache-Control", "no-store");
        x.getResponseHeaders().add("Content-Type", "text/html; charset=utf-8");
        x.sendResponseHeaders(200, b.length);
        try (OutputStream o = x.getResponseBody()) { o.write(b); }
    }

    static void send(HttpExchange x, int code, String type, String body) throws IOException {
        byte[] b = body.getBytes(StandardCharsets.UTF_8);
        x.getResponseHeaders().add("Content-Type", type + "; charset=utf-8");
        x.getResponseHeaders().add("Cache-Control", "no-store");
        x.sendResponseHeaders(code, b.length);
        try (OutputStream o = x.getResponseBody()) { o.write(b); }
    }

    static Map<String, String> form(HttpExchange x) throws IOException {
        byte[] b = x.getRequestBody().readNBytes(20000);
        Map<String, String> m = new HashMap<>();
        for (String kv : new String(b, StandardCharsets.UTF_8).split("&")) {
            if (kv.isEmpty()) continue;
            int i = kv.indexOf('=');
            String k = URLDecoder.decode(i < 0 ? kv : kv.substring(0, i), StandardCharsets.UTF_8);
            String v = i < 0 ? "" : URLDecoder.decode(kv.substring(i + 1), StandardCharsets.UTF_8);
            m.put(k, v);
        }
        return m;
    }

    static void login(HttpExchange x) throws IOException {
        byte[] r = new byte[32]; RNG.nextBytes(r);
        String t = hex(r);
        sessions.put(t, System.currentTimeMillis() + SESSION_MS);
        x.getResponseHeaders().add("Set-Cookie", "sid=" + t + "; Path=/; Max-Age=" + (SESSION_MS / 1000) + "; HttpOnly; SameSite=Strict");
        send(x, 200, "application/json", "{}");
    }

    static String session(HttpExchange x) {
        String c = x.getRequestHeaders().getFirst("Cookie"); if (c == null) return null;
        for (String p : c.split(";\\s*")) if (p.startsWith("sid=")) {
            String t = p.substring(4); Long e = sessions.get(t);
            if (e != null && e > System.currentTimeMillis()) return t;
            sessions.remove(t);
        }
        return null;
    }

    // ---------- data ----------
    static String q(String s) {
        StringBuilder sb = new StringBuilder("\"");
        for (char c : s.toCharArray()) {
            if (c == '"' || c == '\\') sb.append('\\').append(c);
            else if (c < 0x20) sb.append(String.format("\\u%04x", (int) c));
            else sb.append(c);
        }
        return sb.append('"').toString();
    }

    static synchronized String slotsJson() throws SQLException {
        StringBuilder sb = new StringBuilder("[");
        try (Statement st = db.createStatement(); ResultSet r = st.executeQuery("SELECT id,label,kind,beds,guests,price,updated_at FROM slot ORDER BY id")) {
            boolean first = true;
            while (r.next()) {
                if (!first) sb.append(','); first = false;
                long price = r.getLong(6); boolean np = r.wasNull();
                String u = r.getString(7);
                sb.append("{\"id\":").append(r.getInt(1)).append(",\"label\":").append(q(r.getString(2)))
                  .append(",\"kind\":").append(q(r.getString(3))).append(",\"beds\":").append(q(r.getString(4)))
                  .append(",\"guests\":").append(q(r.getString(5))).append(",\"price\":").append(np ? "null" : String.valueOf(price))
                  .append(",\"updatedAt\":").append(u == null ? "null" : q(u)).append('}');
            }
        }
        return sb.append(']').toString();
    }

    static synchronized String logJson(String query) throws SQLException {
        int limit = 200;
        if (query != null) for (String p : query.split("&")) if (p.startsWith("limit=")) try { limit = Math.max(1, Math.min(1000, Integer.parseInt(p.substring(6)))); } catch (NumberFormatException ignored) {}
        StringBuilder sb = new StringBuilder("[");
        try (PreparedStatement ps = db.prepareStatement("SELECT id,at,slot_label,field,old_value,new_value FROM edit_log ORDER BY id DESC LIMIT ?")) {
            ps.setInt(1, limit); ResultSet r = ps.executeQuery(); boolean first = true;
            while (r.next()) {
                if (!first) sb.append(','); first = false;
                sb.append("{\"id\":").append(r.getInt(1)).append(",\"at\":").append(q(r.getString(2))).append(",\"slot\":").append(q(r.getString(3)))
                  .append(",\"field\":").append(q(r.getString(4))).append(",\"old\":").append(q(r.getString(5))).append(",\"new\":").append(q(r.getString(6))).append('}');
            }
        }
        return sb.append(']').toString();
    }

    static void editSlot(HttpExchange x, String idStr, Map<String, String> f) throws Exception {
        int id;
        try { id = Integer.parseInt(idStr); } catch (NumberFormatException e) { send(x, 404, "application/json", "{\"error\":\"no such slot\"}"); return; }
        String guests = f.getOrDefault("guests", "").trim();
        String priceRaw = f.getOrDefault("price", "").trim().replace(".", "").replace(",", "").replace("$", "").replace(" ", "");
        if (guests.length() > 300) { send(x, 400, "application/json", "{\"error\":\"guest names too long (max 300)\"}"); return; }
        Long price = null;
        if (!priceRaw.isEmpty()) {
            try { price = Long.parseLong(priceRaw); } catch (NumberFormatException e) { send(x, 400, "application/json", "{\"error\":\"price must be a whole number of pesos\"}"); return; }
            if (price < 0 || price > 100_000_000L) { send(x, 400, "application/json", "{\"error\":\"price out of range\"}"); return; }
        }
        String now = ZonedDateTime.now(TZ).format(DateTimeFormatter.ISO_OFFSET_DATE_TIME);
        synchronized (HotelBoard.class) {
            db.setAutoCommit(false);
            try {
                String label, oldG; Long oldP;
                try (PreparedStatement p = db.prepareStatement("SELECT label,guests,price FROM slot WHERE id=?")) {
                    p.setInt(1, id); ResultSet r = p.executeQuery();
                    if (!r.next()) { db.rollback(); send(x, 404, "application/json", "{\"error\":\"no such slot\"}"); return; }
                    label = r.getString(1); oldG = r.getString(2); oldP = r.getLong(3); if (r.wasNull()) oldP = null;
                }
                boolean gChanged = !oldG.equals(guests), pChanged = !Objects.equals(oldP, price);
                if (gChanged || pChanged) {
                    try (PreparedStatement p = db.prepareStatement("UPDATE slot SET guests=?, price=?, updated_at=? WHERE id=?")) {
                        p.setString(1, guests); if (price == null) p.setNull(2, Types.INTEGER); else p.setLong(2, price); p.setString(3, now); p.setInt(4, id); p.executeUpdate();
                    }
                    if (gChanged) log(now, id, label, "guests", oldG, guests);
                    if (pChanged) log(now, id, label, "price", oldP == null ? "" : String.valueOf(oldP), price == null ? "" : String.valueOf(price));
                }
                db.commit();
            } catch (Exception e) { db.rollback(); throw e; } finally { db.setAutoCommit(true); }
        }
        send(x, 200, "application/json", slotsJson());
    }

    static void log(String at, int id, String label, String field, String o, String n) throws SQLException {
        try (PreparedStatement p = db.prepareStatement("INSERT INTO edit_log(at,slot_id,slot_label,field,old_value,new_value) VALUES(?,?,?,?,?,?)")) {
            p.setString(1, at); p.setInt(2, id); p.setString(3, label); p.setString(4, field); p.setString(5, o); p.setString(6, n); p.executeUpdate();
        }
    }
}
