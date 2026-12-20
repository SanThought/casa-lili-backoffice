global using Dapper;
global using Microsoft.Data.Sqlite;
global using System.Text;
global using System.Text.Json;
global using System.Globalization;
global using System.Text.RegularExpressions;
global using System.Security.Cryptography;

public sealed class Problem(string reason) : Exception(reason);

public record Person
{
    public string Name { get; set; } = "";
    public string DocType { get; set; } = "CC";
    public string Doc { get; set; } = "";
    public string Nationality { get; set; } = "";
    public string Residence { get; set; } = "";
    public string Origin { get; set; } = "";
    public string Birth { get; set; } = "";
    public string Gender { get; set; } = "";
    public string Occupation { get; set; } = "";
    public string Destination { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public bool Foreign { get; set; }
    public long Registry { get; set; }
}
public record Stay
{
    public long Id { get; set; }
    public int Version { get; set; }
    public string Status { get; set; } = "reserved";
    public int Room { get; set; }
    public string Start { get; set; } = "";
    public string End { get; set; } = "";
    public string Arrival { get; set; } = "";
    public string Departure { get; set; } = "";
    public string Booker { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Source { get; set; } = "";
    public string Platform { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Booked { get; set; } = "";
    public string Purpose { get; set; } = "";
    public string Note { get; set; } = "";
    public long? Total { get; set; }
    public long? Commission { get; set; }
    public string Currency { get; set; } = "COP";
    public string ExternalStatus { get; set; } = "";
    public string Imported { get; set; } = "";
    public List<Person> Guests { get; set; } = [];
}
public record Payment(long Id, long StayId, long Amount, string Method, string At, string Actor);
public record Entry(Stay Stay, long Payment = 0, string Method = "", long Draft = 0, bool History = false);
public record Draft(long Id, string Origin, string Warning, string Payload, string Created, string State);
public record Mark(long StayId, string Kind, string At, string Actor);
public record Staff(string Username, string Hash, string Role, string Stamp);
public record Change(long Id, string Actor, string Action, long StayId, string At);
public static class Desk
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Bogota");
    public static string Now => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone).ToString("yyyy-MM-ddTHH:mm:sszzz");
    public static string Today => Now[..10];
    public static readonly string[] Rooms = ["Suite", "Doble", "Doble", "Mixta", "Doble", "Doble", "Mixta", "Doble"];
    public static bool Date(string? s) => DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    public static void Require(bool ok, string why) { if (!ok) throw new Problem(why); }
    public static string Key(Stay s) => string.IsNullOrWhiteSpace(s.Reference) ? "" : (s.Platform + "|" + s.Reference).Trim().ToUpperInvariant();
    public static void Check(Stay s)
    {
        Require(s.Room is >= 1 and <= 8, "Selecciona una habitación.");
        Require(Date(s.Start) && Date(s.End) && string.CompareOrdinal(s.End, s.Start) > 0, "La salida debe ser posterior a la llegada.");
        Require((DateOnly.Parse(s.End).DayNumber - DateOnly.Parse(s.Start).DayNumber) <= 730, "Revisa las fechas de la reserva.");
        Require(s.Total is >= 0 and <= 99999999999 && s.Currency == "COP", "Confirma el valor total en pesos colombianos.");
        Require(s.Commission is null || s.Commission >= 0 && s.Commission <= s.Total, "Revisa la comisión.");
        Require(!string.IsNullOrWhiteSpace(s.Channel), "Selecciona el canal de reserva.");
        Require(s.Guests is { Count: > 0 and <= 30 } && s.Guests.All(g => !string.IsNullOrWhiteSpace(g?.Name)), "Falta el nombre de un huésped.");
        Require(s.Status is "reserved" or "active" or "closed" or "cancelled" or "history", "Estado desconocido.");
        Require(s.Status != "active" || string.CompareOrdinal(s.Start, Today) <= 0 && string.CompareOrdinal(s.End, Today) > 0, "Revisa las fechas antes de registrar la llegada.");
        Require(s.Status != "history" || string.CompareOrdinal(s.End, Today) <= 0, "El historial solo admite fechas pasadas.");
        Require(s.Status != "active" || s.Guests.All(g => !string.IsNullOrWhiteSpace(g.Doc) && !string.IsNullOrWhiteSpace(g.DocType)), "Falta el documento de un huésped.");
        Require(s.Guests.All(g => string.IsNullOrEmpty(g.Birth) || Date(g.Birth) && string.CompareOrdinal(g.Birth, Today) <= 0), "Revisa la fecha de nacimiento.");
        Require(Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(s)) < 60000, "Registro demasiado largo.");
    }
}
