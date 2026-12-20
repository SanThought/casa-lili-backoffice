using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using static Desk;

public class Mailbox(Store store) : BackgroundService
{
    readonly SemaphoreSlim gate = new(1, 1);
    public string Last { get; private set; } = "Sin revisar";
    public bool Configured => File.Exists(Path.Combine(store.Root, "imap.json"));
    public record Options(string Host, string User, string Password, string Folder, int Port = 993);
    public async Task<string> Poll(CancellationToken token)
    {
        if (!Configured) return Last = "Sin configurar";
        if (!await gate.WaitAsync(0, token)) return "En curso";
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            var ct = timeout.Token;
            var options = JsonSerializer.Deserialize<Options>(File.ReadAllText(Path.Combine(store.Root, "imap.json")), Json)!;
            Require(!string.IsNullOrWhiteSpace(options.Folder) && !options.Folder.Equals("INBOX", StringComparison.OrdinalIgnoreCase), "Elige una carpeta exclusiva.");
            using var client = new ImapClient { Timeout = 30000 };
            await client.ConnectAsync(options.Host, options.Port, SecureSocketOptions.SslOnConnect, ct);
            await client.AuthenticateAsync(options.User, options.Password, ct);
            var folder = await client.GetFolderAsync(options.Folder, ct);
            await folder.OpenAsync(FolderAccess.ReadOnly, ct);
            int added = 0, skipped = 0, reviewed = 0;
            var prefix = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{options.Host}|{options.User}|{options.Folder}|{folder.UidValidity}"))) + ":";
            using var db = store.Open();
            var seen = db.Query<string>("SELECT uid FROM mailSeen").ToHashSet();
            if (folder.Count > 0)
            {
                var entries = await folder.FetchAsync(0, -1, MessageSummaryItems.UniqueId | MessageSummaryItems.Size, ct);
                foreach (var item in entries.Reverse().Where(i => !seen.Contains(prefix + i.UniqueId)).Take(50))
                {
                    reviewed++;
                    var uid = prefix + item.UniqueId;
                    try
                    {
                        Require(item.Size is > 0 and <= 5_000_000, "Tamaño");
                        using var stream = await folder.GetStreamAsync(item.UniqueId, ct);
                        added += store.Stage([Imports.Mail(stream, "Auto")], "IMAP", uid);
                    }
                    catch (Exception ex) when (ex is Problem or FormatException or MimeKit.ParseException)
                    {
                        skipped++;
                        store.Stage([], "IMAP", uid);
                        db.Execute("INSERT INTO changes(actor,action,stayId,at) VALUES('IMAP',@msg,0,@at)", new { msg = $"Revisar correo UID {item.UniqueId} en origen", at = Now });
                    }
                }
            }
            await client.DisconnectAsync(true, ct);
            return Last = $"{Now[..16]} · {reviewed} revisados · {added} nuevos · {skipped} sin leer (ver actividad)";
        }
        catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested)
        {
            return Last = "No se pudo leer el correo. Revisa la conexión, la carpeta y el acceso IMAP.";
        }
        finally { gate.Release(); }
    }
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (Configured) await Poll(ct);
            await Task.Delay(TimeSpan.FromMinutes(10), ct);
        }
    }
}
public sealed class Snapshots(Store store) : BackgroundService
{
    public string Last { get; private set; } = "Pendiente";
    public string Folder => Environment.GetEnvironmentVariable("LILI_BACKUP") ?? Path.Combine(store.Root, "copias");
    public string KeyFile => Path.Combine(store.Root, "recovery.key");
    readonly object mutex = new();
    public string Save()
    {
        lock (mutex)
        {
            Directory.CreateDirectory(Folder);
            if (!File.Exists(KeyFile))
            {
                if (Directory.EnumerateFiles(Folder, "*.lili").Any()) throw new Problem("Falta la clave de recuperación.");
                File.WriteAllBytes(KeyFile, RandomNumberGenerator.GetBytes(32));
            }
            var path = Path.Combine(store.Root, Guid.NewGuid() + ".tmp");
            try
            {
                using (var db = store.Open())
                using (var dest = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
                {
                    dest.Open(); db.BackupDatabase(dest);
                }
                var bytes = File.ReadAllBytes(path);
                byte[] output = new byte[bytes.Length + 28];
                RandomNumberGenerator.Fill(output.AsSpan(0, 12));
                using var aes = new AesGcm(File.ReadAllBytes(KeyFile), 16);
                aes.Encrypt(output.AsSpan(0, 12), bytes, output.AsSpan(28), output.AsSpan(12, 16));
                var target = Path.Combine(Folder, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff") + ".lili");
                File.WriteAllBytes(target + ".part", output); File.Move(target + ".part", target);
                var copies = Directory.EnumerateFiles(Folder, "*.lili").OrderDescending().ToList();
                var keep = copies.Take(48).Concat(copies.GroupBy(p => string.Concat(Path.GetFileName(p).Take(8))).Take(30).Select(g => g.First())).ToHashSet();
                foreach (var file in copies.Except(keep).Where(p => Regex.IsMatch(Path.GetFileName(p), @"^\d{8}-\d{6}-\d{7}\.lili$"))) File.Delete(file);
                return Last = Now;
            }
            finally { File.Delete(path); }
        }
    }
    public static void Restore(string input, string key, string target)
    {
        byte[] raw = File.ReadAllBytes(input);
        using var aes = new AesGcm(File.ReadAllBytes(key), 16);
        var clear = new byte[raw.Length - 28];
        aes.Decrypt(raw.AsSpan(0, 12), raw.AsSpan(28), raw.AsSpan(12, 16), clear);
        using (var f = new FileStream(target, FileMode.CreateNew)) f.Write(clear);
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = target, Pooling = false }.ToString());
        db.Open(); Require(db.ExecuteScalar<string>("PRAGMA integrity_check") == "ok", "Copia dañada.");
    }
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { Save(); } catch { Last = "Error de respaldo. Revisa el destino y la clave."; }
            await Task.Delay(TimeSpan.FromHours(1), ct);
        }
    }
}
