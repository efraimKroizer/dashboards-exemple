using Microsoft.Extensions.Options;
using StoreChain.Dashboards.Api.Options;

namespace StoreChain.Dashboards.Api.Budget;

public interface IBudgetTreeSource
{
    string Name { get; }
    Task<List<BudgetRow>> FetchAsync(CancellationToken ct);
}

/// <summary>Reads the budget tree from the ERP API (X-Api-Key header).</summary>
public sealed class ApiBudgetTreeSource(HttpClient http, IOptions<BudgetApiOptions> options, ILogger<ApiBudgetTreeSource> log)
    : IBudgetTreeSource
{
    public string Name => "api";

    public async Task<List<BudgetRow>> FetchAsync(CancellationToken ct)
    {
        var o = options.Value;
        var sep = o.BaseUrl.Contains('?') ? '&' : '?';
        var url = $"{o.BaseUrl}{sep}treeNo={o.TreeNo}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("X-Api-Key", o.ApiKey);
        req.Headers.Accept.ParseAdd("application/json");

        log.LogInformation("Fetching budget tree {TreeNo} from {Url}", o.TreeNo, o.BaseUrl);
        using var res = await http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
            throw new BudgetSourceException($"The budget API returned {(int)res.StatusCode} {res.ReasonPhrase}.");

        var body = await res.Content.ReadAsStringAsync(ct);
        var rows = BudgetRowParser.ParseJson(body);
        if (rows.Count == 0) throw new BudgetSourceException("The budget API returned no accounts.");
        return rows;
    }
}

/// <summary>Reads a saved response (JSON, or the tab-separated export of it) from disk.</summary>
public sealed class SampleBudgetTreeSource(IOptions<BudgetApiOptions> options, IWebHostEnvironment env) : IBudgetTreeSource
{
    public string Name => "sample";

    public async Task<List<BudgetRow>> FetchAsync(CancellationToken ct)
    {
        var path = options.Value.SampleDataPath;
        if (!Path.IsPathRooted(path)) path = Path.Combine(env.ContentRootPath, path);
        if (!File.Exists(path)) throw new BudgetSourceException($"Sample data file not found: {path}");

        var text = await File.ReadAllTextAsync(path, ct);
        var trimmed = text.TrimStart('﻿', ' ', '\r', '\n', '\t');
        return trimmed.StartsWith('[') || trimmed.StartsWith('{')
            ? BudgetRowParser.ParseJson(trimmed)
            : BudgetRowParser.ParseDelimited(trimmed, path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) && !trimmed.Split('\n')[0].Contains('\t') ? ',' : '\t');
    }
}

public sealed class BudgetSourceException(string message) : Exception(message);
