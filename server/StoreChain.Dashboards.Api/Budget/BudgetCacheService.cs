using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StoreChain.Dashboards.Api.Data;
using StoreChain.Dashboards.Api.Options;

namespace StoreChain.Dashboards.Api.Budget;

/// <summary>
/// Keeps the budget tree for <see cref="BudgetApiOptions.CacheHours"/>: in memory, and in the database so
/// restarts do not refetch. A refresh can be forced by authorised users.
/// </summary>
public sealed class BudgetCacheService(
    IServiceScopeFactory scopes,
    IOptions<BudgetApiOptions> options,
    ILogger<BudgetCacheService> log)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private BudgetTree? _tree;

    private TimeSpan Ttl => TimeSpan.FromHours(Math.Max(1, options.Value.CacheHours));
    private int TreeNo => options.Value.TreeNo;

    public async Task<BudgetTree> GetAsync(CancellationToken ct = default)
    {
        var current = _tree;
        if (current is not null && Fresh(current.Snapshot.FetchedAt)) return current;

        await _lock.WaitAsync(ct);
        try
        {
            if (_tree is not null && Fresh(_tree.Snapshot.FetchedAt)) return _tree;

            var stored = await LoadStoredAsync(ct);
            if (stored is not null && Fresh(stored.FetchedAt))
            {
                _tree = new BudgetTree(stored);
                return _tree;
            }

            try
            {
                return await FetchAndStoreAsync(ct);
            }
            catch (Exception ex) when (stored is not null || _tree is not null)
            {
                // Serve stale data rather than nothing when the API is unavailable.
                log.LogError(ex, "Budget fetch failed; serving the previous snapshot");
                _tree ??= new BudgetTree(stored!);
                return _tree;
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<BudgetTree> RefreshAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            return await FetchAndStoreAsync(ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    private bool Fresh(DateTimeOffset fetchedAt) => DateTimeOffset.UtcNow - fetchedAt < Ttl;

    private async Task<BudgetTree> FetchAndStoreAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var source = scope.ServiceProvider.GetRequiredService<IBudgetTreeSource>();
        var rows = await source.FetchAsync(ct);
        var snapshot = new BudgetSnapshot { FetchedAt = DateTimeOffset.UtcNow, Source = source.Name, Rows = rows };
        log.LogInformation("Fetched {Count} budget accounts from {Source}", rows.Count, source.Name);

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entity = await db.BudgetSnapshots.FirstOrDefaultAsync(x => x.TreeNo == TreeNo, ct);
        if (entity is null) db.BudgetSnapshots.Add(entity = new BudgetSnapshotEntity { TreeNo = TreeNo });
        entity.FetchedAt = snapshot.FetchedAt;
        entity.Source = snapshot.Source;
        entity.Payload = JsonSerializer.Serialize(snapshot);
        await db.SaveChangesAsync(ct);

        _tree = new BudgetTree(snapshot);
        return _tree;
    }

    private async Task<BudgetSnapshot?> LoadStoredAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entity = await db.BudgetSnapshots.AsNoTracking().FirstOrDefaultAsync(x => x.TreeNo == TreeNo, ct);
            return entity is null ? null : JsonSerializer.Deserialize<BudgetSnapshot>(entity.Payload);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Could not read the stored budget snapshot");
            return null;
        }
    }
}
