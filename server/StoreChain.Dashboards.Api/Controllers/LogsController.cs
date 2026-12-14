using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using StoreChain.Dashboards.Api.Auth;
using StoreChain.Dashboards.Api.Data;
using StoreChain.Dashboards.Api.Logging;

namespace StoreChain.Dashboards.Api.Controllers;

public sealed record PagedResult<T>(List<T> Items, int Total, int Page, int PageSize);

public sealed record ErrorLogItem(long Id, DateTimeOffset Timestamp, string Level, string Source, string Category, string Message,
    string? Path, string? Method, string? UserEmail, string? TraceId, bool HasDetails);

public sealed record ErrorLogDetail(long Id, DateTimeOffset Timestamp, string Level, string Source, string Category, string Message,
    string? Details, string? Path, string? Method, Guid? UserId, string? UserEmail, string? TraceId, string? Ip, string? UserAgent);

public sealed record AccessLogItem(long Id, DateTimeOffset Timestamp, string Event, int StatusCode, string? UserEmail, string? Role,
    string? Path, string? Method, string? Detail, string? Ip, string? UserAgent);

public sealed record LogSummary(int ErrorsLast24h, int AccessLast24h, List<EventCount> AccessByEvent7d);
public sealed record EventCount(string Event, int Count);

public sealed record ClientErrorReport(
    [MaxLength(40)] string? Kind,
    [Required] string Message,
    string? Stack,
    [MaxLength(1000)] string? Url);

public sealed record RouteDeniedReport([Required, MaxLength(500)] string Path, [MaxLength(300)] string? Reason);

[ApiController]
[Route("api/logs")]
public sealed class LogsController(AppDbContext db, LogQueue queue, ClientReportLimiter clientLimit) : ControllerBase
{
    public const string ClientRateLimit = "client-reports";

    // ---------------- reading ----------------

    [HttpGet("summary")]
    [Authorize]
    [Access(AccessLogs = true)]
    public async Task<LogSummary> Summary(CancellationToken ct)
    {
        var dayAgo = DateTimeOffset.UtcNow.AddDays(-1);
        var weekAgo = DateTimeOffset.UtcNow.AddDays(-7);
        var errors = HttpContext.Access().CanViewErrorLogs ? await db.ErrorLogs.CountAsync(e => e.Timestamp >= dayAgo, ct) : 0;
        var access = await db.AccessLogs.CountAsync(e => e.Timestamp >= dayAgo, ct);
        var byEvent = await db.AccessLogs.Where(e => e.Timestamp >= weekAgo)
            .GroupBy(e => e.Event).Select(g => new EventCount(g.Key, g.Count()))
            .ToListAsync(ct);
        return new LogSummary(errors, access, byEvent.OrderByDescending(e => e.Count).ToList());
    }

    [HttpGet("errors")]
    [Authorize]
    [Access(ErrorLogs = true)]
    public async Task<PagedResult<ErrorLogItem>> Errors(
        [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to, [FromQuery] string? level,
        [FromQuery] string? source, [FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var query = db.ErrorLogs.AsNoTracking().AsQueryable();
        if (from is not null) query = query.Where(e => e.Timestamp >= from);
        if (to is not null) query = query.Where(e => e.Timestamp < to);
        if (!string.IsNullOrWhiteSpace(level)) query = query.Where(e => e.Level == level);
        if (!string.IsNullOrWhiteSpace(source)) query = query.Where(e => e.Source == source);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{EscapeLike(q.Trim())}%";
            query = query.Where(e => EF.Functions.ILike(e.Message, like) || EF.Functions.ILike(e.Category, like)
                || (e.Path != null && EF.Functions.ILike(e.Path, like)) || (e.UserEmail != null && EF.Functions.ILike(e.UserEmail, like))
                || (e.TraceId != null && EF.Functions.ILike(e.TraceId, like)));
        }

        (page, pageSize) = Paging(page, pageSize);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(e => e.Timestamp).ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => new ErrorLogItem(e.Id, e.Timestamp, e.Level, e.Source, e.Category,
                e.Message.Length > 400 ? e.Message.Substring(0, 400) + "…" : e.Message,
                e.Path, e.Method, e.UserEmail, e.TraceId, e.Details != null))
            .ToListAsync(ct);
        return new PagedResult<ErrorLogItem>(items, total, page, pageSize);
    }

    [HttpGet("errors/{id:long}")]
    [Authorize]
    [Access(ErrorLogs = true)]
    public async Task<ActionResult<ErrorLogDetail>> Error(long id, CancellationToken ct)
    {
        var e = await db.ErrorLogs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null) return NotFound();
        return new ErrorLogDetail(e.Id, e.Timestamp, e.Level, e.Source, e.Category, e.Message, e.Details, e.Path, e.Method,
            e.UserId, e.UserEmail, e.TraceId, e.Ip, e.UserAgent);
    }

    [HttpGet("access")]
    [Authorize]
    [Access(AccessLogs = true)]
    public async Task<PagedResult<AccessLogItem>> Access(
        [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to, [FromQuery(Name = "event")] string? evt,
        [FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        var query = db.AccessLogs.AsNoTracking().AsQueryable();
        if (from is not null) query = query.Where(e => e.Timestamp >= from);
        if (to is not null) query = query.Where(e => e.Timestamp < to);
        if (!string.IsNullOrWhiteSpace(evt)) query = query.Where(e => e.Event == evt);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{EscapeLike(q.Trim())}%";
            query = query.Where(e => (e.UserEmail != null && EF.Functions.ILike(e.UserEmail, like))
                || (e.Path != null && EF.Functions.ILike(e.Path, like)) || (e.Detail != null && EF.Functions.ILike(e.Detail, like))
                || (e.Ip != null && EF.Functions.ILike(e.Ip, like)));
        }

        (page, pageSize) = Paging(page, pageSize);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(e => e.Timestamp).ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => new AccessLogItem(e.Id, e.Timestamp, e.Event, e.StatusCode, e.UserEmail, e.Role, e.Path, e.Method,
                e.Detail, e.Ip, e.UserAgent))
            .ToListAsync(ct);
        return new PagedResult<AccessLogItem>(items, total, page, pageSize);
    }

    // ---------------- reports from the browser ----------------

    /// <summary>
    /// An unhandled error in the browser. Open to signed-out users too (e.g. errors on the login page),
    /// so it is limited per IP and also system-wide.
    /// </summary>
    [HttpPost("client")]
    [AllowAnonymous]
    [EnableRateLimiting(ClientRateLimit)]
    public IActionResult ClientError(ClientErrorReport report)
    {
        if (!clientLimit.TryAcquire()) return StatusCode(StatusCodes.Status429TooManyRequests);

        var (userId, email, _) = RequestInfo.User(HttpContext);
        queue.Enqueue(new ErrorLogEntity
        {
            Timestamp = DateTimeOffset.UtcNow,
            Level = "Error",
            Source = "client",
            Category = LogQueue.Truncate(report.Kind ?? "error", 40)!,
            Message = LogQueue.Truncate(report.Message, 2000)!,
            Details = LogQueue.Truncate(report.Stack, 20_000),
            Path = LogQueue.Truncate(report.Url, 500),
            UserId = userId,
            UserEmail = email,
            TraceId = LogQueue.TraceId(HttpContext),
            Ip = RequestInfo.Ip(HttpContext),
            UserAgent = RequestInfo.UserAgent(HttpContext),
        });
        return NoContent();
    }

    /// <summary>The client's route guard blocked navigation to a screen or branch the user may not see.</summary>
    [HttpPost("route-denied")]
    [Authorize]
    [Access]
    [EnableRateLimiting(ClientRateLimit)]
    public IActionResult RouteDenied(RouteDeniedReport report)
    {
        var (userId, email, role) = RequestInfo.User(HttpContext);
        queue.Enqueue(new AccessLogEntity
        {
            Timestamp = DateTimeOffset.UtcNow,
            Event = AccessEvents.ClientRouteDenied,
            StatusCode = 403,
            UserId = userId,
            UserEmail = email,
            Role = role,
            Path = LogQueue.Truncate(report.Path, 500),
            Method = "NAV",
            Detail = LogQueue.Truncate(report.Reason, 300),
            Ip = RequestInfo.Ip(HttpContext),
            UserAgent = RequestInfo.UserAgent(HttpContext),
        });
        return NoContent();
    }

    private static (int Page, int PageSize) Paging(int page, int pageSize) => (Math.Max(1, page), Math.Clamp(pageSize, 10, 200));

    private static string EscapeLike(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
