using System.Text;
using ClosedXML.Excel;

namespace Sureshot.Application.Common;

/// <summary>Reads the first sheet of an .xlsx file, or a .csv file, into header-keyed rows.</summary>
public static class TabularFile
{
    public record Row(int Number, IReadOnlyDictionary<string, string> Cells);

    public static List<Row> Read(Stream stream, string fileName, string? preferredSheet = null)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var raw = ext switch
        {
            ".xlsx" => ReadXlsx(stream, preferredSheet),
            ".csv" => ReadCsv(stream),
            _ => throw AppException.Validation("import.file_type", "Upload a .csv or .xlsx file."),
        };
        if (raw.Count == 0) throw AppException.Validation("import.empty", "The file is empty.");
        var headers = raw[0].Select(NormaliseHeader).ToList();
        var rows = new List<Row>();
        for (var i = 1; i < raw.Count; i++)
        {
            if (raw[i].All(string.IsNullOrWhiteSpace)) continue;
            var cells = new Dictionary<string, string>();
            for (var c = 0; c < headers.Count; c++)
                if (!string.IsNullOrEmpty(headers[c])) cells[headers[c]] = c < raw[i].Count ? raw[i][c].Trim() : "";
            rows.Add(new Row(i + 1, cells));
        }
        return rows;
    }

    private static string NormaliseHeader(string h) =>
        System.Text.RegularExpressions.Regex.Replace(
            new string(h.Trim().ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray()), "_+", "_").Trim('_');

    private static List<List<string>> ReadXlsx(Stream stream, string? preferredSheet)
    {
        using var wb = new XLWorkbook(stream);
        var ws = (preferredSheet is null ? null : wb.Worksheets.FirstOrDefault(w => string.Equals(w.Name, preferredSheet, StringComparison.OrdinalIgnoreCase)))
                 ?? wb.Worksheets.First();
        var range = ws.RangeUsed();
        var result = new List<List<string>>();
        if (range is null) return result;
        foreach (var row in range.Rows())
            result.Add(row.Cells().Select(c => c.GetFormattedString()).ToList());
        return result;
    }

    /// <summary>RFC 4180 CSV: quoted fields, doubled quotes, newlines inside quotes. UTF-8 with or without BOM.</summary>
    internal static List<List<string>> ReadCsv(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (ch == '"') inQuotes = false;
                else field.Append(ch);
                continue;
            }
            switch (ch)
            {
                case '"': inQuotes = true; break;
                case ',': row.Add(field.ToString()); field.Clear(); break;
                case '\r': break;
                case '\n': row.Add(field.ToString()); field.Clear(); rows.Add(row); row = new List<string>(); break;
                default: field.Append(ch); break;
            }
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }
}
