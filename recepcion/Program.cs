using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using static Desk;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var root = Path.GetFullPath(Environment.GetEnvironmentVariable("LILI_DATA") ?? Path.Combine(AppContext.BaseDirectory, "var"));
var store = new Store(root);
if (args is ["restore", var backup, var key, var target])
{
    Snapshots.Restore(backup, key, target); Console.WriteLine("Copia restaurada y verificada."); return;
}
store.Init();
var hasher = new PasswordHasher<string>();
if (args is ["user", var name, var role])
{
    Require(role is "admin" or "desk" && Regex.IsMatch(name, "^[a-zA-Z0-9_.-]{2,40}$"), "Usa un nombre corto y el rol desk o admin.");
    Console.Write("Contraseña nueva (mínimo 12 caracteres): ");
    string pw = "";
    if (Console.IsInputRedirected) pw = Console.ReadLine() ?? "";
    else while (true)
    {
        var k = Console.ReadKey(true);
        if (k.Key == ConsoleKey.Enter) break;
        if (k.Key == ConsoleKey.Backspace && pw.Length > 0) pw = pw[..^1];
        else if (!char.IsControl(k.KeyChar)) pw += k.KeyChar;
    }
    Require(pw.Length >= 12, "Contraseña demasiado corta.");
    using var db = store.Open();
    db.Execute("INSERT OR REPLACE INTO staff VALUES(@name,@hash,@role,@stamp)", new { name, hash = hasher.HashPassword(name, pw), role, stamp = Guid.NewGuid().ToString() });
    Console.WriteLine("Cuenta configurada."); return;
}
if (args is ["backup"]) { Console.WriteLine(new Snapshots(store).Save()); return; }
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot")) ? AppContext.BaseDirectory : Directory.GetCurrentDirectory() });
builder.Host.UseWindowsService(o => o.ServiceName = "CasaLili");
builder.WebHost.UseUrls("http://127.0.0.1:" + (Environment.GetEnvironmentVariable("LILI_PORT") ?? "8092"));
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 10_000_000);
var protection = builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(root, "keys")));
if (OperatingSystem.IsWindows()) protection.ProtectKeysWithDpapi(protectToLocalMachine: true);
builder.Services.AddSingleton(store);
builder.Services.AddSingleton<Mailbox>(); builder.Services.AddHostedService(sp => sp.GetRequiredService<Mailbox>());
builder.Services.AddSingleton<Snapshots>(); builder.Services.AddHostedService(sp => sp.GetRequiredService<Snapshots>());
builder.Services.AddRazorPages();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429; o.AddFixedWindowLimiter("signin", lim => { lim.Window = TimeSpan.FromMinutes(1); lim.PermitLimit = 12; });
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "Lili.Desk"; o.Cookie.SameSite = SameSiteMode.Strict; o.Cookie.HttpOnly = true;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
    o.Events.OnValidatePrincipal = c =>
    {
        using var db = store.Open();
        if (db.ExecuteScalar<string>("SELECT stamp FROM staff WHERE username=@u", new { u = c.Principal?.Identity?.Name }) != c.Principal?.FindFirstValue("stamp")) c.RejectPrincipal();
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();
var app = builder.Build();
app.Use(async (ctx, next) =>
{
    var req = ctx.Request;
    var remote = Environment.GetEnvironmentVariable("LILI_REMOTE_HOST");
    if (!new[] { "localhost", "127.0.0.1", remote }.Contains(req.Host.Host, StringComparer.OrdinalIgnoreCase)) { ctx.Response.StatusCode = 400; return; }
    if (req.Host.Host == remote) req.Scheme = "https";
    ctx.Response.Headers["Cache-Control"] = "no-store";
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
    if (req.Method != "GET" && req.Headers["X-Casa-Lili"] != "1") { ctx.Response.StatusCode = 403; return; }
    try { await next(); }
    catch (Problem ex) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsJsonAsync(new { error = ex.Message }); }
    catch (Exception ex) when (!ctx.Response.HasStarted)
    {

        app.Logger.LogWarning("Solicitud fallida {Type}", ex.GetType().Name);
        ctx.Response.StatusCode = 500; await ctx.Response.WriteAsJsonAsync(new { error = "No se completó la operación. Revisa los datos y el espacio en disco." });
    }
});
app.UseStaticFiles(); app.UseRouting(); app.UseRateLimiter(); app.UseAuthentication(); app.UseAuthorization();
app.MapRazorPages();
app.MapPost("/login", async (Login login, HttpContext context) =>
{
    using var db = store.Open();
    var u = db.QuerySingleOrDefault<Staff>("SELECT * FROM staff WHERE username=@Username", login);
    if (u == null || hasher.VerifyHashedPassword(u.Username, u.Hash, login.Password) == PasswordVerificationResult.Failed) return Results.Unauthorized();
    var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, u.Username), new Claim(ClaimTypes.Role, u.Role), new Claim("stamp", u.Stamp)], CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(new ClaimsPrincipal(identity)); return Results.Ok();
}).RequireRateLimiting("signin");
var api = app.MapGroup("/api").RequireAuthorization();
api.MapPost("/logout", async (HttpContext ctx) => await ctx.SignOutAsync());
api.MapGet("/desk", (ClaimsPrincipal u) => new { user = u.Identity!.Name, admin = u.IsInRole("admin"), data = store.Summary() });
api.MapGet("/stay/{id:long}", (long id) => { using var db = store.Open(); return Store.Get(db, id); });
api.MapPost("/save", (Entry e, ClaimsPrincipal u) => store.Save(e, u.Identity!.Name!, u.IsInRole("admin")));
api.MapPost("/action/{op}/{id:long}", (string op, long id, ClaimsPrincipal u) =>
{
    if (op == "ignore" && !u.IsInRole("admin")) return Results.Forbid();
    store.Operation(op, id, u.Identity!.Name!); return Results.Ok();
});
var admin = api.MapGroup("/admin").RequireAuthorization(p => p.RequireRole("admin"));
admin.MapGet("/inbox", () => store.Inbox());
admin.MapGet("/health", (Mailbox mail, Snapshots copies) =>
{
    using var db = store.Open();
    return new { mail.Configured, mail.Last, backup = copies.Last, activity = db.Query<Change>("SELECT * FROM changes ORDER BY id DESC LIMIT 60") };
});
admin.MapPost("/backup", (Snapshots copies) => new { at = copies.Save() });
admin.MapPost("/mail", async (Mailbox mail, CancellationToken ct) => new { message = await mail.Poll(ct) });
admin.MapPost("/import", async (HttpRequest req, ClaimsPrincipal u) =>
{
    var form = await req.ReadFormAsync();
    var f = form.Files.GetFile("file") ?? throw new Problem("Falta el archivo.");
    Require(f.Length is > 0 and < 9_900_000, "Archivo vacío o demasiado grande.");
    using var stream = new MemoryStream(); await f.CopyToAsync(stream); stream.Position = 0;
    string provider = form["provider"].ToString();
    Require(provider is "Auto" or "Booking.com" or "Airbnb" or "Casa Lili", "Origen desconocido.");
    List<Proposal> rows;
    try { rows = Imports.FileData(stream, Path.GetExtension(f.FileName).ToLowerInvariant(), provider); }
    catch (Exception ex) when (ex is not Problem) { throw new Problem("No se pudo leer el archivo. Prueba con CSV UTF-8 o Excel sin contraseña."); }
    var added = store.Stage(rows, u.Identity!.Name!);
    return new { added, duplicates = rows.Count - added };
});
admin.MapGet("/export/{kind}", (string kind, ClaimsPrincipal u) =>
{
    using var db = store.Open();
    using (var tx = db.BeginTransaction()) { Store.Log(db, tx, u.Identity!.Name!, "Exportación " + kind); tx.Commit(); }
    var stays = Store.All(db).ToList();
    if (kind == "xlsx") return Results.File(Workbook.Export(stays, Store.Payments(db).ToList()), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "casa-lili.xlsx");

    if (kind == "json") return Results.File(JsonSerializer.SerializeToUtf8Bytes(new { stays, payments = Store.Payments(db), reports = Store.Marks(db) }, Json), "application/json", "casa-lili.json");
    var csv = new StringBuilder("\uFEFF");
    void Row(params object?[] cells) => csv.AppendLine(string.Join(';', cells.Select(v =>
    {
        string x = v?.ToString() ?? "";
        if (v is string && Regex.IsMatch(x, @"^\s*[=+\-@]")) x = "'" + x;
        return "\"" + x.Replace("\"", "\"\"") + "\"";
    })));
    if (kind == "guests")
    {
        Row("ID reserva", "Nombre completo", "Tipo doc", "Nº documento", "Nacionalidad", "Fecha nacimiento", "Residencia", "Procedencia", "Destino", "Género", "Profesión", "Correo", "Teléfono", "Consecutivo", "Llegada", "Salida");
        foreach (var s in stays) foreach (var g in s.Guests) Row(s.Id, g.Name, g.DocType, g.Doc, g.Nationality, g.Birth, g.Residence, g.Origin, g.Destination, g.Gender, g.Occupation, g.Email, g.Phone, g.Registry, s.Arrival, s.Departure);
    }
    else
    {
        var paid = Store.Payments(db).ToLookup(p => p.StayId);
        Row("ID", "Titular", "Fecha ingreso", "Fecha salida", "Habitación", "Canal", "Fuente", "Código reserva", "Estado", "Valor total (COP)", "Comisión", "Pagos", "Saldo", "Llegada real", "Salida real");
        foreach (var s in stays)
        {
            var amount = paid[s.Id].Sum(p => p.Amount);
            Row(s.Id, s.Guests[0].Name, s.Start, s.End, s.Room, s.Channel, s.Source, s.Reference, s.Status, s.Total, s.Commission, amount, s.Total - amount, s.Arrival, s.Departure);
        }
    }
    return Results.File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv;charset=utf-8", kind == "guests" ? "huespedes.csv" : "reservas.csv");
});
app.Run();
record Login(string Username, string Password);
