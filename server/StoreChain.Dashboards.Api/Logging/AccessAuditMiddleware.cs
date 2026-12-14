namespace StoreChain.Dashboards.Api.Logging;

/// <summary>
/// Records every API request that ends in 401 or 403 in the access log. Code that refuses a request can add the
/// reason (and, for sign-in attempts, the e-mail that was tried) with <see cref="AuditExtensions.Audit"/>.
/// </summary>
public sealed class AccessAuditMiddleware(RequestDelegate next, LogQueue queue)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);

        var status = context.Response.StatusCode;
        if (status is not (StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden)) return;
        if (!context.Request.Path.StartsWithSegments("/api")) return;

        var (userId, email, role) = RequestInfo.User(context);
        context.Items.TryGetValue(AuditExtensions.EventKey, out var evt);
        context.Items.TryGetValue(AuditExtensions.DetailKey, out var detail);
        context.Items.TryGetValue(AuditExtensions.EmailKey, out var attemptedEmail);

        queue.Enqueue(new AccessLogEntity
        {
            Timestamp = DateTimeOffset.UtcNow,
            Event = evt as string ?? (status == StatusCodes.Status401Unauthorized ? AccessEvents.MissingToken : AccessEvents.Forbidden),
            StatusCode = status,
            UserId = userId,
            UserEmail = email ?? attemptedEmail as string,
            Role = role,
            Path = RequestInfo.Path(context),
            Method = context.Request.Method,
            Detail = LogQueue.Truncate(detail as string, 1000),
            Ip = RequestInfo.Ip(context),
            UserAgent = RequestInfo.UserAgent(context),
        });
    }
}

public static class AuditExtensions
{
    internal const string EventKey = "audit.event";
    internal const string DetailKey = "audit.detail";
    internal const string EmailKey = "audit.email";

    /// <summary>Describes why this request is refused, for the access log.</summary>
    public static void Audit(this HttpContext http, string accessEvent, string? detail = null, string? email = null)
    {
        http.Items[EventKey] = accessEvent;
        if (detail is not null) http.Items[DetailKey] = detail;
        if (email is not null) http.Items[EmailKey] = email;
    }
}
