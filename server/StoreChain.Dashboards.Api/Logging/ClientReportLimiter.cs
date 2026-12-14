using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using StoreChain.Dashboards.Api.Options;

namespace StoreChain.Dashboards.Api.Logging;

/// <summary>
/// System-wide cap on browser error reports (all users and IPs together), on top of the per-IP limit.
/// Keeps a flood of reports, e.g. a bug that throws on every page for every user, or abuse of the anonymous
/// endpoint, from filling the error log.
/// </summary>
public sealed class ClientReportLimiter : IDisposable
{
    private readonly SlidingWindowRateLimiter _limiter;
    private readonly ILogger<ClientReportLimiter> _log;
    private int _rejecting; // 1 while reports are being rejected, so the warning is written once per burst

    public ClientReportLimiter(IOptions<LogStoreOptions> options, ILogger<ClientReportLimiter> log)
    {
        _log = log;
        _limiter = new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, options.Value.ClientReportsPerHourTotal),
            Window = TimeSpan.FromHours(1),
            SegmentsPerWindow = 6, // permits come back every 10 minutes
            QueueLimit = 0,
        });
    }

    /// <summary>True when the report may be stored.</summary>
    public bool TryAcquire()
    {
        using var lease = _limiter.AttemptAcquire();
        if (lease.IsAcquired)
        {
            Interlocked.Exchange(ref _rejecting, 0);
            return true;
        }

        if (Interlocked.Exchange(ref _rejecting, 1) == 0)
            _log.LogWarning("Browser error reports reached the system-wide limit; further reports are dropped until the limit frees up.");
        return false;
    }

    public void Dispose() => _limiter.Dispose();
}
