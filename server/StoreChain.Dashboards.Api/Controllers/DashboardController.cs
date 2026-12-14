using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StoreChain.Dashboards.Api.Auth;
using StoreChain.Dashboards.Api.Budget;
using StoreChain.Dashboards.Api.Dashboards;
using StoreChain.Dashboards.Api.Data;
using StoreChain.Dashboards.Api.Logging;

namespace StoreChain.Dashboards.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public sealed class DashboardController(DashboardService dashboards, BudgetCacheService cache) : ControllerBase
{
    /// <summary>Data date, year and pace; available to anyone allowed at least one dashboard.</summary>
    [HttpGet("budget/meta")]
    [Access]
    public async Task<ActionResult<DataMeta>> Meta(CancellationToken ct)
    {
        if (HttpContext.Access().Screens.Count == 0)
        {
            HttpContext.Audit(AccessEvents.Forbidden, "אין למשתמש הרשאה לאף דשבורד");
            return Forbid403();
        }
        return await dashboards.GetMetaAsync(ct);
    }

    /// <summary>Fetches the budget tree again, ignoring the one-day cache.</summary>
    [HttpPost("budget/refresh")]
    [Access(Refresh = true)]
    public async Task<DataMeta> Refresh(CancellationToken ct)
    {
        await cache.RefreshAsync(ct);
        return await dashboards.GetMetaAsync(ct);
    }

    [HttpGet("dashboard/macro")]
    [Access(Screen = Screens.Macro)]
    public Task<MacroDashboard> Macro(CancellationToken ct) =>
        dashboards.GetMacroAsync(HttpContext.Access().BranchSet, ct);

    [HttpGet("dashboard/branches")]
    [Access(Screen = Screens.Branches)]
    public Task<BranchesDashboard> Branches(CancellationToken ct) =>
        dashboards.GetBranchesAsync(HttpContext.Access().BranchSet, ct);

    [HttpGet("dashboard/branches/{key}")]
    [Access(Screen = Screens.BranchCard)]
    public async Task<ActionResult<BranchCard>> BranchCard(string key, CancellationToken ct)
    {
        var access = HttpContext.Access();
        if (!access.CanSeeBranch(key))
        {
            HttpContext.Audit(AccessEvents.BranchForbidden, $"ניסיון לצפות בסניף שאינו בהרשאה: {key}");
            return Forbid403();
        }
        var card = await dashboards.GetBranchCardAsync(key, access.BranchSet, ct);
        return card is null ? NotFound() : card;
    }

    private ObjectResult Forbid403() =>
        StatusCode(403, new ProblemDetails { Status = 403, Title = "אין הרשאה לנתונים אלה" });
}
