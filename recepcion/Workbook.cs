using System.IO.Compression;
using System.Xml;
using static Desk;

public static class Workbook
{
    private const string SheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackNs = "http://schemas.openxmlformats.org/package/2006/relationships";

    // Use inline text for user fields. Excel must not evaluate names or notes as formulas.
    private static void WriteSheet(ZipArchive zip, int index, IEnumerable<object?[]> rows)
    {
        using var stream = zip.CreateEntry($"xl/worksheets/sheet{index}.xml").Open();
        using var xml = XmlWriter.Create(stream);
        xml.WriteStartElement("worksheet", SheetNs);
        xml.WriteStartElement("sheetViews", SheetNs);
        xml.WriteStartElement("sheetView", SheetNs);
        xml.WriteAttributeString("workbookViewId", "0");
        xml.WriteStartElement("pane", SheetNs);
        xml.WriteAttributeString("ySplit", "1");
        xml.WriteAttributeString("topLeftCell", "A2");
        xml.WriteAttributeString("state", "frozen");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteStartElement("cols", SheetNs);
        xml.WriteStartElement("col", SheetNs);
        xml.WriteAttributeString("min", "1");
        xml.WriteAttributeString("max", "26");
        xml.WriteAttributeString("width", "23");
        xml.WriteAttributeString("customWidth", "1");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteStartElement("sheetData", SheetNs);
        int n = 0;
        foreach (var row in rows)
        {
            xml.WriteStartElement("row", SheetNs);
            xml.WriteAttributeString("r", (++n).ToString());
            for (int i = 0; i < row.Length; i++)
            {
                var value = row[i];
                if (value == null) continue;
                xml.WriteStartElement("c", SheetNs);
                xml.WriteAttributeString("r", $"{(char)('A'+i)}{n}");
                if (value is long or int)
                    xml.WriteElementString("v", SheetNs, value.ToString());
                else
                {
                    xml.WriteAttributeString("t", "inlineStr");
                    xml.WriteStartElement("is", SheetNs);
                    var text = Regex.Replace(value.ToString()!, @"[\x00-\x08\x0B\x0C\x0E-\x1F]", "");
                    xml.WriteElementString("t", SheetNs, text);
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.WriteEndElement();
    }
    static IEnumerable<object?[]> Reservations(List<Stay> stays, ILookup<long, Payment> payments)
    {
        yield return ["ID","Fecha ingreso","Fecha salida","Habitación","Canal","Código reserva","Titular","Valor total (COP)","Comisión","Fuente","Estado","Pagos","Saldo","Llegada real","Salida real","Fecha de reserva","Notas","Plataforma","Motivo","Reservado por"];
        foreach (var s in stays)
        {
            var paid = payments[s.Id].Sum(x => x.Amount);
            yield return [s.Id,s.Start,s.End,s.Room,s.Channel,s.Reference,s.Guests[0].Name,s.Total,s.Commission,s.Source,s.Status,paid,s.Total-paid,s.Arrival,s.Departure,s.Booked,s.Note,s.Platform,s.Purpose,s.Booker];
        }
    }
    static IEnumerable<object?[]> Guests(List<Stay> stays)
    {
        yield return ["ID reserva","Nombre completo","Tipo doc","Nº documento","Fecha nacimiento","Nacionalidad","Procedencia","Residencia","Correo","Teléfono","Titular (Sí/No)","Género","Profesión","Destino","Consecutivo"];
        foreach (var s in stays)
            foreach (var g in s.Guests)
                yield return [s.Id,g.Name,g.DocType,g.Doc,g.Birth,g.Nationality,g.Origin,g.Residence,g.Email,g.Phone,g==s.Guests[0]?"Sí":"No",g.Gender,g.Occupation,g.Destination,g.Registry];
    }
    static IEnumerable<object?[]> Payments(List<Payment> rows)
    {
        yield return ["ID reserva","Fecha y hora","Valor","Medio","Registrado por"];
        foreach (var p in rows) yield return [p.StayId,p.At,p.Amount,p.Method,p.Actor];
    }
    public static byte[] Export(List<Stay> stays,List<Payment> payments)
    {
        using var buffer = new MemoryStream();
        using (var z = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            void Part(string path, string data)
            {
                using var writer = new StreamWriter(z.CreateEntry(path).Open());
                writer.Write(data);
            }
            string[] names = ["Reservas", "Huespedes", "Pagos"];
            var indices = Enumerable.Range(1, names.Length);
            Part("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
              string.Concat(indices.Select(i=>$"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>"))+"</Types>");
            Part("_rels/.rels", $"<Relationships xmlns=\"{PackNs}\"><Relationship Id=\"book\" Type=\"{RelNs}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Part("xl/workbook.xml", $"<workbook xmlns=\"{SheetNs}\" xmlns:r=\"{RelNs}\"><sheets>" +
              string.Concat(indices.Select(i=>$"<sheet name=\"{names[i-1]}\" sheetId=\"{i}\" r:id=\"r{i}\"/>"))+"</sheets></workbook>");
            Part("xl/_rels/workbook.xml.rels",$"<Relationships xmlns=\"{PackNs}\">" +
              string.Concat(indices.Select(i=>$"<Relationship Id=\"r{i}\" Type=\"{RelNs}/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>"))+"</Relationships>");
            WriteSheet(z,1,Reservations(stays,payments.ToLookup(p=>p.StayId)));
            WriteSheet(z,2,Guests(stays));
            WriteSheet(z,3,Payments(payments));
        }
        return buffer.ToArray();
    }
}
