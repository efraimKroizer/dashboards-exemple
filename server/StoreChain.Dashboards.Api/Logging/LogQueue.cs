using System.Diagnostics;
using System.Threading.Channels;

namespace StoreChain.Dashboards.Api.Logging;

/// <summary>
/// In-memory queue between the code that logs and <see cref="LogWriterService"/>, so writing a log entry
/// never slows down or fails a request. When the queue is full the oldest entries are dropped.
/// </summary>
public sealed class LogQueue
{
    private readonly Channel<object> _channel = Channel.CreateBounded<object>(new BoundedChannelOptions(10_000)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
    });

    public ChannelReader<object> Reader => _channel.Reader;

    public void Enqueue(ErrorLogEntity entry) => _channel.Writer.TryWrite(entry);
    public void Enqueue(AccessLogEntity entry) => _channel.Writer.TryWrite(entry);

    /// <summary>The id shown to users and stored with the log entry (W3C trace id when available).</summary>
    public static string TraceId(HttpContext? http) =>
        Activity.Current?.TraceId.ToString() ?? http?.TraceIdentifier ?? "";

    public static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max] + "…";
}

/// <summary>Request details shared by both logs.</summary>
public static class RequestInfo
{
    public static (Guid? UserId, string? Email, string? Role) User(HttpContext http)
    {
        var u = http.User;
        if (u.Identity?.IsAuthenticated != true) return (null, null, null);
        var sub = u.FindFirst("sub")?.Value;
        return (Guid.TryParse(sub, out var id) ? id : null, u.FindFirst("email")?.Value, u.FindFirst("role")?.Value);
    }

    public static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();

    public static string? UserAgent(HttpContext http) => LogQueue.Truncate(http.Request.Headers.UserAgent.ToString(), 400);

    public static string Path(HttpContext http) => LogQueue.Truncate(http.Request.Path + http.Request.QueryString, 500)!;
}
