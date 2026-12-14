using System.Globalization;
using System.Text;
using System.Text.Json;

namespace StoreChain.Dashboards.Api.Budget;

/// <summary>One account of the budget tree with its 12 monthly values for the current year.</summary>
public sealed class BudgetRow
{
    public string AccountNo { get; set; } = "";
    public string AccountName { get; set; } = "";
    public string ParentAccountNo { get; set; } = "";
    public int Level { get; set; }
    public bool IsGroup { get; set; }
    public int Year { get; set; }
    public decimal[] Planned { get; set; } = new decimal[12];
    public decimal[] Executed { get; set; } = new decimal[12];
    public decimal[] Reserved { get; set; } = new decimal[12];
    public decimal[] OpenRequirements { get; set; } = new decimal[12];
}

public sealed class BudgetSnapshot
{
    public DateTimeOffset FetchedAt { get; set; }
    public string Source { get; set; } = "";
    public List<BudgetRow> Rows { get; set; } = new();
}

/// <summary>Builds <see cref="BudgetRow"/>s from the API's JSON or from the tab-separated export of it.</summary>
public static class BudgetRowParser
{
    public static List<BudgetRow> ParseJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var array = FindArray(doc.RootElement)
            ?? throw new InvalidDataException("The budget-tree response does not contain an array of accounts.");

        var rows = new List<BudgetRow>();
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var fields = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in item.EnumerateObject())
            {
                fields[p.Name] = p.Value.ValueKind switch
                {
                    JsonValueKind.String => p.Value.GetString(),
                    JsonValueKind.Null or JsonValueKind.Undefined => null,
                    _ => p.Value.GetRawText(),
                };
            }
            var row = FromFields(fields);
            if (row is not null) rows.Add(row);
        }
        return rows;
    }

    private static JsonElement? FindArray(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Array) return e;
        if (e.ValueKind != JsonValueKind.Object) return null;
        foreach (var name in new[] { "data", "items", "rows", "result", "results", "value", "accounts" })
        {
            foreach (var p in e.EnumerateObject())
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    var found = FindArray(p.Value);
                    if (found is not null) return found;
                }
            }
        }
        return null;
    }

    public static List<BudgetRow> ParseDelimited(string text, char delimiter = '\t')
    {
        var records = ReadRecords(text, delimiter);
        if (records.Count == 0) return new();
        var header = records[0].Select(h => h.Trim()).ToArray();
        var rows = new List<BudgetRow>();
        foreach (var rec in records.Skip(1))
        {
            if (rec.Count == 1 && string.IsNullOrWhiteSpace(rec[0])) continue;
            var fields = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < header.Length && i < rec.Count; i++) fields[header[i]] = rec[i];
            var row = FromFields(fields);
            if (row is not null) rows.Add(row);
        }
        return rows;
    }

    /// <summary>RFC-4180 style reader: quoted fields may contain delimiters, doubled quotes and new lines.</summary>
    private static List<List<string>> ReadRecords(string text, char delimiter)
    {
        var records = new List<List<string>>();
        var record = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else field.Append(c);
            }
            else if (c == '"' && field.Length == 0) inQuotes = true;
            else if (c == delimiter) { record.Add(field.ToString()); field.Clear(); }
            else if (c == '\r') { }
            else if (c == '\n') { record.Add(field.ToString()); field.Clear(); records.Add(record); record = new(); }
            else field.Append(c);
        }
        if (field.Length > 0 || record.Count > 0) { record.Add(field.ToString()); records.Add(record); }
        return records;
    }

    private static BudgetRow? FromFields(IReadOnlyDictionary<string, string?> f)
    {
        var accountNo = Get(f, "AccountNo")?.Trim();
        if (string.IsNullOrEmpty(accountNo)) return null;

        var row = new BudgetRow
        {
            AccountNo = accountNo,
            AccountName = (Get(f, "AccountName") ?? "").Replace('\n', ' ').Replace("\r", "").Trim(),
            ParentAccountNo = Get(f, "ParentAccountNo")?.Trim() ?? "",
            Level = (int)Num(Get(f, "AccountLevel")),
            IsGroup = Num(Get(f, "TreeNodeType")) == 1,
            Year = (int)Num(Get(f, "CurrentBudgetYear")),
        };
        for (var m = 0; m < 12; m++)
        {
            var mm = (m + 1).ToString("00");
            row.Planned[m] = Num(Get(f, $"Current_Planed_{mm}") ?? Get(f, $"Current_Planned_{mm}"));
            row.Executed[m] = Num(Get(f, $"Current_Execution_{mm}"));
            row.Reserved[m] = Num(Get(f, $"Current_Reserved_{mm}"));
            row.OpenRequirements[m] = Num(Get(f, $"Current_OpenRequirements_{mm}"));
        }
        return row;
    }

    private static string? Get(IReadOnlyDictionary<string, string?> f, string key) => f.TryGetValue(key, out var v) ? v : null;

    private static decimal Num(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0;
        if (decimal.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return Math.Round(d, 2);
        if (double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var dbl)) return Math.Round((decimal)dbl, 2);
        return 0;
    }
}
