using Microsoft.Extensions.Options;
using StoreChain.Dashboards.Api.Options;

namespace StoreChain.Dashboards.Api.Logging;

/// <summary>
/// Sends server log entries to the error log: warnings and above from this application, errors and above from
/// everything else (ASP.NET Core, HttpClient…). Unhandled request exceptions arrive here through ASP.NET Core's
/// exception-handler middleware, together with the request, user and trace id.
/// </summary>
[ProviderAlias("Database")]
public sealed class DbLoggerProvider(LogQueue queue, IHttpContextAccessor http, IOptionsMonitor<LogStoreOptions> options) : ILoggerProvider
{
    private const string AppPrefix = "StoreChain.";

    public ILogger CreateLogger(string categoryName) => new DbLogger(categoryName, this);

    public void Dispose() { }

    private bool Enabled(string category, LogLevel level)
    {
        if (level == LogLevel.None) return false;
        // Excluded to avoid loops when the database itself fails (the failure surfaces in application code anyway).
        if (category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)) return false;
        if (category == typeof(LogWriterService).FullName) return false;
        var min = category.StartsWith(AppPrefix, StringComparison.Ordinal) ? options.CurrentValue.AppMinimumLevel : LogLevel.Error;
        return level >= min;
    }

    private void Write(string category, LogLevel level, string message, Exception? exception)
    {
        var ctx = http.HttpContext;
        var entry = new ErrorLogEntity
        {
            Timestamp = DateTimeOffset.UtcNow,
            Level = level.ToString(),
            Source = "server",
            Category = LogQueue.Truncate(category, 200)!,
            Message = LogQueue.Truncate(string.IsNullOrWhiteSpace(message) ? exception?.Message ?? "" : message, 2000)!,
            Details = LogQueue.Truncate(exception?.ToString(), 20_000),
            TraceId = LogQueue.TraceId(ctx),
        };
        if (exception is not null && !entry.Message.Contains(exception.Message, StringComparison.Ordinal))
            entry.Message = LogQueue.Truncate($"{entry.Message} — {exception.GetType().Name}: {exception.Message}", 2000)!;

        if (ctx is not null)
        {
            try
            {
                (entry.UserId, entry.UserEmail, _) = RequestInfo.User(ctx);
                entry.Path = RequestInfo.Path(ctx);
                entry.Method = ctx.Request.Method;
                entry.Ip = RequestInfo.Ip(ctx);
                entry.UserAgent = RequestInfo.UserAgent(ctx);
            }
            catch (ObjectDisposedException)
            {
                // The request ended while a background task was still logging.
            }
        }
        else
        {
            entry.TraceId = System.Diagnostics.Activity.Current?.TraceId.ToString();
        }

        queue.Enqueue(entry);
    }

    private sealed class DbLogger(string category, DbLoggerProvider provider) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => provider.Enabled(category, logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            provider.Write(category, logLevel, formatter(state, exception), exception);
        }
    }
}
