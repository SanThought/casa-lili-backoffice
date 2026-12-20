using ExcelDataReader;
using HtmlAgilityPack;
using MimeKit;
using System.IO.Compression;
using static Desk;

public record Proposal(string Origin, string Warning, Stay Data);
public static partial class Imports
{
    static string Norm(string s) => Regex.Replace(s.Normalize(NormalizationForm.FormD).ToLowerInvariant(), "[^a-z0-9]", "");
    static string Cell(object? obj) => obj switch
    {
        DateTime dt => dt.ToString("yyyy-MM-dd"),
        double d => d.ToString("0.########", CultureInfo.InvariantCulture),
        _ => obj?.ToString()?.Trim() ?? ""
    };
    public static string Day(string val)
    {
        var s = val.Trim();
        if (double.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d > 20000 && d < 70000) return DateTime.FromOADate(d).ToString("yyyy-MM-dd");
        if (Date(s)) return s;
        s = Regex.Replace(s, @"(?i)\b(?:de|mon|tue|wed|thu|fri|sat|sun|lun|mar\.|mié|jue|vie|sáb|dom)\b[., ]*", " ").Trim();
        foreach (var c in new[] { "es-CO", "en-GB", "en-US" })
            if (Regex.IsMatch(s, @"\b\d{4}\b") && DateTime.TryParse(s, CultureInfo.GetCultureInfo(c), DateTimeStyles.AllowWhiteSpaces, out var date))
                return date.ToString("yyyy-MM-dd");
        return "";
    }
    static long? Amount(string s)
    {
        s = Regex.Replace(s, @"(?i)(COP|\$|\s)", "");
        if (Regex.IsMatch(s, @"^\d{1,3}([.,]\d{3})+([.,]00)?$")) s = Regex.Replace(Regex.Replace(s, @"[.,]00$", ""), @"[.,]", "");
        else s = Regex.Replace(s, @"[.,]0{1,2}$", "");
        return long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : null;
    }
    sealed class Row : Dictionary<string, string>
    {
        public string V(string aliases) => aliases.Split('|').Select(k => this.GetValueOrDefault(Norm(k), "")).FirstOrDefault(s => s.Length > 0) ?? "";
        public Person Guest()
        {
            var doc = V("documento|n documento|numero documento|document number|num_doc");
            var parts = Regex.Match(doc, @"^(CC|TI|CE|PAS|PPT|OTRO)[. \-]+(.+)$", RegexOptions.IgnoreCase);
            var nat = V("nacionalidad|nationality|pais");
            var type = V("tipo doc|tipo documento|tipo_doc");
            return new Person
            {
                Name = V("nombre completo|nombres y apellidos|nombre|guest name|guest_names|guest full name|guest|nombre del huésped|nombre huésped|huesped|titular|name"),
                Doc = parts.Success ? parts.Groups[2].Value : doc,
                DocType = parts.Success ? parts.Groups[1].Value.ToUpperInvariant() : type == "" ? "CC" : type,
                Birth = Day(V("fecha nacimiento|fecha nacim|fecha nac|birth")),
                Nationality = nat,
                Origin = V("ciudad país de origen|procedencia|origin"),
                Residence = V("residencia|ciudad|residence|direccion"),
                Email = V("correo|correo electronico|email|guest email|email address|contact email"),
                Phone = V("telefono|phone|contact|phone number|guest phone|contact phone number|teléfono de contacto"),
                Foreign = nat != "" && Norm(nat) is not ("colombia" or "colombiana" or "colombiano" or "co" or "col")
            };
        }
        public Stay Reservation(string provider)
        {
            var guest = Guest();
            var reference = V("book_nr|reservation number|reservation id|booking confirmation number|confirmation number|booking number|booking id|confirmation code|código de confirmación|código reserva|número de reserva|número de confirmación|n de reserva|n reserva|reserva n|referencia|reference|codigo_reserva");
            var channel = V("canal|channel|plataforma");
            var legacy = V("reserva");
            if (legacy != "")
            {
                var parts = legacy.Split(' ', 2);
                if (channel == "") channel = parts[0];
                if (reference == "" && parts.Length > 1) reference = parts[1];
            }
            if (provider == "Auto") provider = V("book_nr|booker name|reservation number") != "" ? "Booking.com" :
                V("confirmation code|código de confirmación") != "" ? "Airbnb" : channel != "" ? channel : "Casa Lili";
            if (Norm(provider) == "booking") provider = "Booking.com";
            var currency = V("currency|moneda").ToUpperInvariant();
            var price = V("valor total COP|valor|total|total price|precio total|price|precio|importe|earnings|ingresos|gross amount|importe total");
            var code = Regex.Match(price, @"(?i)\b[A-Z]{3}\b");
            if (currency == "" && code.Success) currency = code.Value.ToUpperInvariant();
            var s = new Stay
            {
                Reference = reference != "" ? reference : V("id"),
                Platform = provider,
                Channel = channel == "" ? provider : channel,
                Start = Day(V("arrival|check in|fecha de llegada|fecha de entrada|entrada|fecha ingreso|fecha ing|fecha|start date|fecha de inicio|llegada|start|check in date")),
                End = Day(V("departure|check out|fecha de salida|fecha salida|fecha sal|end date|fecha de finalización|salida|end|check out date")),
                Total = Amount(price),
                Commission = Amount(V("commission|comisión|service fee")),
                Currency = currency == "" ? "COP" : currency,
                ExternalStatus = V("status|estado"),
                Booked = Day(V("book date|booking date|fecha de reserva|booked on|reservada el")),
                Booker = V("booker name|booked by|reservado por|nombre del cliente"),
                Source = V("source|fuente"),
                Room = int.TryParse(V("habitación|room|hab"), out var room) ? room : 0,
                Note = V("notas|notes"),
                Guests = [guest]
            };
            if (guest.Name == "") guest.Name = s.Booker;
            return s;
        }
    }
    static IEnumerable<Row> Rows(IEnumerable<string[]> lines)
    {
        string[]? header = null;
        foreach (var a in lines)
        {
            if (header == null)
            {
                if (a.Any(x => Norm(x) is "guest" or "guestname" or "guestnames" or "nombre" or "booknr" or "nombresyapellidos" or "titular" or "nombrecompleto" or "arrival" or "checkin" or "name" or "idreserva" or "confirmationcode" or "nombredelhuesped" or "fechaingreso" or "reservationnumber" or "nombredelcliente" or "fechadellegada" or "fechadeentrada" or "entrada" or "startdate"))
                    header = a.Select(Norm).ToArray();
                continue;
            }
            var row = new Row();
            for (int j = 0; j < Math.Min(a.Length, header.Length); j++) if (header[j] != "" && a[j] != "") row[header[j]] = a[j];
            if (row.Count > 0) yield return row;
        }
    }
    static IEnumerable<string[]> Lines(IExcelDataReader reader)
    {
        int count = 0;
        while (reader.Read())
        {
            Require(++count < 15000, "Divide el archivo en hojas más pequeñas.");
            yield return Enumerable.Range(0, Math.Min(100, reader.FieldCount)).Select(i => Cell(reader.GetValue(i))).ToArray();
        }
    }
    static int GetFirstNonWhitespace(this Stream input) { input.Position = 0; int n; do { n = input.ReadByte(); } while (n is 32 or 13 or 10 or 9); return n; }
    static IEnumerable<string[]> HtmlTable(string text)
    {
        var doc = new HtmlDocument(); doc.LoadHtml(text);
        return doc.DocumentNode.Descendants("tr").Select(r => r.ChildNodes.Where(x => x.Name is "td" or "th").Select(x => HtmlEntity.DeEntitize(x.InnerText).Trim()).ToArray());
    }
    public static List<Proposal> FileData(Stream input, string ext, string provider)
    {
        if (ext == ".eml") return [Mail(input, provider)];
        Require(ext is ".xls" or ".xlsx" or ".csv", "Usa CSV, XLS, XLSX o EML.");
        var data = new List<Row>(); var people = new List<Row>();
        if (ext != ".csv" && input.ReadByte() == 80 && input.ReadByte() == 75)
        {
            input.Position = 0;
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, true);
            Require(zip.Entries.Count <= 1000 && zip.Entries.Sum(x => x.Length) < 60_000_000, "Libro demasiado grande.");
        }
        input.Position = 0;
        if (ext == ".xls" && input.ReadByte() != '\xd0' && input.GetFirstNonWhitespace() == '<')
        {
            input.Position = 0;
            data.AddRange(Rows(HtmlTable(new StreamReader(input).ReadToEnd())));
        }
        else
        {
            input.Position = 0;
            using var reader = ext == ".csv" ? ExcelReaderFactory.CreateCsvReader(input, new ExcelReaderConfiguration { AutodetectSeparators = [',', ';', '\t'] }) : ExcelReaderFactory.CreateReader(input);
            do
            {
                if (Norm(reader.Name ?? "") == "huespedes" && reader.ResultsCount > 1) people.AddRange(Rows(Lines(reader)));
                else if (reader.ResultsCount <= 1 || Norm(reader.Name ?? "") == "reservas" || data.Count == 0) data.AddRange(Rows(Lines(reader)));
            } while (reader.NextResult());
        }
        var lookup = people.Where(p => p.V("id reserva") != "" && p.Guest().Name != "").ToLookup(p => p.V("id reserva"));
        var result = new List<Proposal>();
        foreach (var row in data)
        {
            var s = row.Reservation(provider);
            var group = lookup[row.V("id")].OrderByDescending(x => Norm(x.V("titular si no")) == "si").Select(x => x.Guest()).ToList();
            if (group.Count > 0) s.Guests = group;
            if (s.Guests[0].Name == "" && s.Start == "") continue;
            var warnings = new List<string>();
            if (row.ContainsKey("nombresyapellidos")) warnings.Add("Libro por persona. Comprueba el grupo y evita repetir el cobro.");
            if (s.Start == "" || s.End == "") warnings.Add("Verifica las fechas con el archivo.");
            if (s.Reference == "") warnings.Add("Sin código externo. Verifica si ya existe.");
            if (s.Currency != "COP" || s.Total == null) warnings.Add("Confirma moneda y total en COP.");
            if (row.V("earnings|ingresos") != "") warnings.Add("El ingreso puede ser neto. Verifica el precio bruto.");
            if (s.ExternalStatus != "") warnings.Add("Estado original: " + s.ExternalStatus);
            result.Add(new(ext[1..].ToUpperInvariant(), string.Join(" ", warnings), s));
        }
        Require(result.Count > 0, "No encontré filas reconocibles. Comprueba los encabezados con la plantilla.");
        return result;
    }
    public static Proposal Mail(Stream stream, string provider)
    {
        var msg = MimeMessage.Load(stream);
        var text = msg.TextBody ?? "";
        if (text == "" && msg.HtmlBody != null)
        {
            var html = new HtmlDocument(); html.LoadHtml(msg.HtmlBody);
            text = string.Join("\n", html.DocumentNode.Descendants().Where(n => n.NodeType == HtmlNodeType.Text && n.ParentNode?.Name is not ("style" or "script")).Select(n => HtmlEntity.DeEntitize(n.InnerText).Trim()).Where(x => x != ""));
        }
        Require(text.Length < 500000, "Mensaje demasiado grande.");
        var lines = text.Split(['\n', '\r'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var row = new Row();
        for (int i = 0; i < lines.Length; i++)
        {
            var pair = lines[i].Split(':', 2, StringSplitOptions.TrimEntries);
            if (pair[0].Length > 55) continue;
            var key = Norm(pair[0]);
            if (key == "") continue;
            row.TryAdd(key, pair.Length > 1 && pair[1] != "" ? pair[1] : lines.ElementAtOrDefault(i + 1) ?? "");
        }
        var subject = msg.Subject ?? "";
        if (provider == "Auto")
        {
            var host = msg.From.Mailboxes.FirstOrDefault()?.Address.Split('@').Last().ToLowerInvariant() ?? "";
            if (host == "booking.com" || host.EndsWith(".booking.com")) provider = "Booking.com";
            if (host == "airbnb.com" || host.EndsWith(".airbnb.com")) provider = "Airbnb";
        }
        var s = row.Reservation(provider);
        var code = Regex.Match(subject, @"(?i)(?:reserva(?:tion)?|confirmation|confirmación|booking)\s*(?:number|número|no\.?|nº|#|:)?\s*([A-Z0-9-]*\d[A-Z0-9-]{4,})\b");
        if (s.Reference == "" && code.Success) s.Reference = code.Groups[1].Value;
        if (Regex.IsMatch(subject, "cancel|anula", RegexOptions.IgnoreCase)) s.ExternalStatus = "Cancelación";
        else if (Regex.IsMatch(subject, "modific|cambio|change|update", RegexOptions.IgnoreCase)) s.ExternalStatus = "Modificación";
        Require(s.Reference != "" || s.Start != "" && s.Guests[0].Name != "", "Correo sin reserva reconocible. Revisa el formato o usa la plantilla.");
        return new("Correo", "Verifica el remitente, el estado y los valores con la reserva original. " + s.ExternalStatus, s);
    }
}
