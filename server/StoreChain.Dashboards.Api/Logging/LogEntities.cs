namespace StoreChain.Dashboards.Api.Logging;

/// <summary>An error or warning from the server, or an error reported by the browser.</summary>
public class ErrorLogEntity
{
    public long Id { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    /// <summary>Warning, Error or Critical.</summary>
    public string Level { get; set; } = "";
    /// <summary>"server" or "client".</summary>
    public string Source { get; set; } = "";
    /// <summary>Logger category on the server; error kind on the client.</summary>
    public string Category { get; set; } = "";
    public string Message { get; set; } = "";
    /// <summary>Exception with stack trace.</summary>
    public string? Details { get; set; }
    public string? Path { get; set; }
    public string? Method { get; set; }
    public Guid? UserId { get; set; }
    public string? UserEmail { get; set; }
    /// <summary>Shown to the user with the error message, so a report can be matched to this entry.</summary>
    public string? TraceId { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
}

/// <summary>A refused request: not signed in, no permission, or a refused sign-in.</summary>
public class AccessLogEntity
{
    public long Id { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    /// <summary>See <see cref="AccessEvents"/>.</summary>
    public string Event { get; set; } = "";
    public int StatusCode { get; set; }
    public Guid? UserId { get; set; }
    public string? UserEmail { get; set; }
    public string? Role { get; set; }
    public string? Path { get; set; }
    public string? Method { get; set; }
    public string? Detail { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
}

public static class AccessEvents
{
    public const string MissingToken = "MissingToken";
    public const string InvalidToken = "InvalidToken";
    public const string ExpiredToken = "ExpiredToken";
    public const string InactiveUser = "InactiveUser";
    public const string Forbidden = "Forbidden";
    public const string BranchForbidden = "BranchForbidden";
    public const string AdminRuleViolation = "AdminRuleViolation";
    public const string LoginRefused = "LoginRefused";
    public const string LoginFailed = "LoginFailed";
    public const string ClientRouteDenied = "ClientRouteDenied";

    public static readonly string[] All =
    {
        MissingToken, InvalidToken, ExpiredToken, InactiveUser, Forbidden, BranchForbidden,
        AdminRuleViolation, LoginRefused, LoginFailed, ClientRouteDenied,
    };
}
