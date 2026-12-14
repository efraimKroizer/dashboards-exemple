using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using StoreChain.Dashboards.Api.Data;
using StoreChain.Dashboards.Api.Options;

namespace StoreChain.Dashboards.Api.Auth;

/// <summary>What a signed-in user may see and do, resolved from the users table on every request.</summary>
public sealed record UserAccess(
    Guid Id,
    string Email,
    string? Name,
    UserRole Role,
    IReadOnlyList<string> Screens,
    // Branch keys the user may see; null means every branch.
    IReadOnlyList<string>? Branches,
    bool CanAdmin,
    bool CanRefresh)
{
    public bool HasScreen(string screen) => Screens.Contains(screen);
    public bool CanSeeBranch(string key) => Branches is null || Branches.Contains(key, StringComparer.OrdinalIgnoreCase);
    /// <summary>Error log (technical details): general managers only.</summary>
    public bool CanViewErrorLogs => Role == UserRole.GeneralManager;
    /// <summary>Access log (refused requests): whoever manages users.</summary>
    public bool CanViewAccessLogs => CanAdmin;
    public IReadOnlySet<string>? BranchSet => Branches is null ? null : new HashSet<string>(Branches, StringComparer.OrdinalIgnoreCase);
}

public sealed class AccessService(AppDbContext db, IMemoryCache memory, IOptionsMonitor<BudgetStructureOptions> structure)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    public static Guid? UserId(ClaimsPrincipal principal)
    {
        var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(sub, out var id) ? id : null;
    }

    /// <summary>The caller's access, or null when the user no longer exists or is inactive.</summary>
    public async Task<UserAccess?> GetAsync(ClaimsPrincipal principal, CancellationToken ct = default)
    {
        var id = UserId(principal);
        if (id is null) return null;

        if (memory.TryGetValue(Key(id.Value), out UserAccess? cached)) return cached;

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id.Value, ct);
        var access = user is { IsActive: true } ? Build(user) : null;
        memory.Set(Key(id.Value), access, CacheFor);
        return access;
    }

    public void Invalidate(Guid userId) => memory.Remove(Key(userId));

    public UserAccess Build(AppUser u)
    {
        var branchKeys = structure.CurrentValue.Branches.Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var validBranches = u.BranchKeys.Where(branchKeys.Contains).ToList();

        return u.Role switch
        {
            UserRole.GeneralManager => new(u.Id, u.Email, u.DisplayName, u.Role, Screens.All, null, CanAdmin: true, CanRefresh: true),
            UserRole.UserManager => new(u.Id, u.Email, u.DisplayName, u.Role, Array.Empty<string>(), Array.Empty<string>(), CanAdmin: true, CanRefresh: false),
            UserRole.FinanceOfficer => new(u.Id, u.Email, u.DisplayName, u.Role,
                Screens.All.Where(u.AllowedScreens.Contains).ToList(),
                validBranches.Count == 0 ? null : validBranches,
                CanAdmin: false, CanRefresh: true),
            UserRole.BranchManager => new(u.Id, u.Email, u.DisplayName, u.Role,
                validBranches.Count == 0 ? Array.Empty<string>() : Screens.BranchManagerAllowed.Where(u.AllowedScreens.Contains).ToList(),
                validBranches,
                CanAdmin: false, CanRefresh: false),
            _ => new(u.Id, u.Email, u.DisplayName, u.Role, Array.Empty<string>(), Array.Empty<string>(), false, false),
        };
    }

    private static string Key(Guid id) => $"access:{id}";
}
