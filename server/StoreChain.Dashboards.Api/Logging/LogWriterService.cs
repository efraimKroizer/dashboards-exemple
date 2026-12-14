using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StoreChain.Dashboards.Api.Data;
using StoreChain.Dashboards.Api.Options;

namespace StoreChain.Dashboards.Api.Logging;

/// <summary>Writes queued log entries to the database in batches and deletes entries older than the retention period.</summary>
public sealed class LogWriterService(LogQueue queue, IServiceScopeFactory scopes, IOptions<LogStoreOptions> options) : BackgroundService
{
    private const int BatchSize = 200;
    private static readonly TimeSpan CleanupEvery = TimeSpan.FromHours(12);
    private DateTimeOffset _nextCleanup = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<object>(BatchSize);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await queue.Reader.WaitToReadAsync(stoppingToken))
                {
                    // Give a burst a moment to accumulate, then write it in one round trip.
                    await Task.Delay(500, stoppingToken);
                    while (batch.Count < BatchSize && queue.Reader.TryRead(out var item)) batch.Add(item);
                    await WriteAsync(batch, stoppingToken);
                    batch.Clear();
                }
                await CleanupIfDueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        // Flush what is left on shutdown.
        while (queue.Reader.TryRead(out var item)) batch.Add(item);
        if (batch.Count > 0) await WriteAsync(batch, CancellationToken.None);
    }

    private async Task WriteAsync(List<object> batch, CancellationToken ct)
    {
        if (batch.Count == 0) return;
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ErrorLogs.AddRange(batch.OfType<ErrorLogEntity>());
            db.AccessLogs.AddRange(batch.OfType<AccessLogEntity>());
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Never log through ILogger here: the database logger would queue the failure again.
            Console.Error.WriteLine($"[log-writer] Could not write {batch.Count} log entries: {ex.Message}");
        }
    }

    private async Task CleanupIfDueAsync(CancellationToken ct)
    {
        if (DateTimeOffset.UtcNow < _nextCleanup) return;
        _nextCleanup = DateTimeOffset.UtcNow + CleanupEvery;
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var o = options.Value;
            var errorsBefore = DateTimeOffset.UtcNow.AddDays(-Math.Max(1, o.ErrorRetentionDays));
            var accessBefore = DateTimeOffset.UtcNow.AddDays(-Math.Max(1, o.AccessRetentionDays));
            await db.ErrorLogs.Where(e => e.Timestamp < errorsBefore).ExecuteDeleteAsync(ct);
            await db.AccessLogs.Where(e => e.Timestamp < accessBefore).ExecuteDeleteAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.Error.WriteLine($"[log-writer] Log cleanup failed: {ex.Message}");
        }
    }
}
