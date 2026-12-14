using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using StoreChain.Dashboards.Api.Data;
using StoreChain.Dashboards.Api.Logging;

namespace StoreChain.Dashboards.Api.Auth;

/// <summary>
/// Requires a signed-in, active user and, optionally, a screen permission, the admin permission or the refresh permission.
/// The resolved <see cref="UserAccess"/> is available through <see cref="HttpContextAccessExtensions.Access"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class AccessAttribute : Attribute, IAsyncAuthorizationFilter
{
    /// <summary>Screen key from <see cref="Data.Screens"/>.</summary>
    public string? Screen { get; set; }
    public bool Admin { get; set; }
    public bool Refresh { get; set; }
    public bool ErrorLogs { get; set; }
    public bool AccessLogs { get; set; }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated != true)
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        var access = http.Items[HttpContextAccessExtensions.ItemKey] as UserAccess;
        if (access is null)
        {
            var service = http.RequestServices.GetRequiredService<AccessService>();
            access = await service.GetAsync(http.User, http.RequestAborted);
            if (access is null)
            {
                http.Audit(AccessEvents.InactiveUser, "המשתמש נמחק או הושבת אך עדיין מחזיק אסימון התחברות");
                context.Result = new UnauthorizedObjectResult(new ProblemDetails
                {
                    Status = 401,
                    Title = "המשתמש אינו פעיל במערכת",
                });
                return;
            }
            http.Items[HttpContextAccessExtensions.ItemKey] = access;
        }

        var missing =
            Screen is not null && !access.HasScreen(Screen) ? $"נדרשת הרשאה למסך: {Screens.Labels.GetValueOrDefault(Screen, Screen)}"
            : Admin && !access.CanAdmin ? "נדרשת הרשאת ניהול משתמשים"
            : Refresh && !access.CanRefresh ? "נדרשת הרשאה לרענון נתונים"
            : ErrorLogs && !access.CanViewErrorLogs ? "נדרשת הרשאה ליומן השגיאות"
            : AccessLogs && !access.CanViewAccessLogs ? "נדרשת הרשאה ליומן הגישה"
            : null;
        if (missing is not null)
        {
            http.Audit(AccessEvents.Forbidden, missing);
            context.Result = new ObjectResult(new ProblemDetails { Status = 403, Title = "אין הרשאה" }) { StatusCode = 403 };
        }
    }
}

public static class HttpContextAccessExtensions
{
    internal const string ItemKey = "storechain.access";

    public static UserAccess Access(this HttpContext http) =>
        http.Items[ItemKey] as UserAccess ?? throw new InvalidOperationException("Access was not resolved; add [Access] to the endpoint.");
}
