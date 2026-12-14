using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StoreChain.Dashboards.Api.Auth;
using StoreChain.Dashboards.Api.Data;
using StoreChain.Dashboards.Api.Logging;
using StoreChain.Dashboards.Api.Options;

namespace StoreChain.Dashboards.Api.Controllers;

public sealed record UserDto(Guid Id, string Email, string? DisplayName, UserRole Role, bool IsActive,
    List<string> AllowedScreens, List<string> BranchKeys, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt);

public sealed record UserInput(
    [Required, EmailAddress, MaxLength(320)] string Email,
    [MaxLength(200)] string? DisplayName,
    UserRole Role,
    bool IsActive,
    List<string>? AllowedScreens,
    List<string>? BranchKeys);

public sealed record OptionDto(string Key, string Label);
public sealed record UserOptionsDto(List<OptionDto> Roles, List<OptionDto> Screens, List<string> BranchManagerScreens,
    List<OptionDto> Branches, bool CanManageGeneralManagers);

[ApiController]
[Route("api/users")]
[Authorize]
[Access(Admin = true)]
public sealed class UsersController(AppDbContext db, AccessService access, IOptionsMonitor<BudgetStructureOptions> structure)
    : ControllerBase
{
    private static readonly Dictionary<UserRole, string> RoleLabels = new()
    {
        [UserRole.GeneralManager] = "מנהל כללי",
        [UserRole.FinanceOfficer] = "כלכלן",
        [UserRole.BranchManager] = "מנהל סניף",
        [UserRole.UserManager] = "מנהל משתמשים",
    };

    private UserAccess Me => HttpContext.Access();

    [HttpGet("options")]
    public UserOptionsDto Options() => new(
        RoleLabels.Select(r => new OptionDto(r.Key.ToString(), r.Value)).ToList(),
        Screens.All.Select(s => new OptionDto(s, Screens.Labels[s])).ToList(),
        Screens.BranchManagerAllowed.ToList(),
        structure.CurrentValue.Branches.Select(f => new OptionDto(f.Key, f.Name)).ToList(),
        Me.Role == UserRole.GeneralManager);

    [HttpGet]
    public async Task<List<UserDto>> List(CancellationToken ct) =>
        (await db.Users.AsNoTracking().OrderBy(u => u.Role).ThenBy(u => u.Email).ToListAsync(ct)).Select(ToDto).ToList();

    [HttpPost]
    public async Task<ActionResult<UserDto>> Create(UserInput input, CancellationToken ct)
    {
        if (Validate(input, existing: null) is { } error) return error;

        var email = Normalize(input.Email);
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            return Conflict(new ProblemDetails { Status = 409, Title = "משתמש עם כתובת זו כבר קיים" });

        var now = DateTimeOffset.UtcNow;
        var user = new AppUser { Id = Guid.NewGuid(), Email = email, CreatedAt = now };
        Apply(user, input, now);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(List), ToDto(user));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<UserDto>> Update(Guid id, UserInput input, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        if (Validate(input, user) is { } error) return error;

        var email = Normalize(input.Email);
        if (email != user.Email && await db.Users.AnyAsync(u => u.Email == email && u.Id != id, ct))
            return Conflict(new ProblemDetails { Status = 409, Title = "משתמש עם כתובת זו כבר קיים" });

        user.Email = email;
        Apply(user, input, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        access.Invalidate(user.Id);
        return ToDto(user);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        if (user.Id == Me.Id) return Problem(400, "לא ניתן למחוק את המשתמש שלך");
        if (user.Role == UserRole.GeneralManager && Me.Role != UserRole.GeneralManager)
            return Problem(403, "רק מנהל כללי יכול למחוק מנהל כללי");

        db.Users.Remove(user);
        await db.SaveChangesAsync(ct);
        access.Invalidate(id);
        return NoContent();
    }

    private ActionResult? Validate(UserInput input, AppUser? existing)
    {
        var me = Me;
        var isGm = me.Role == UserRole.GeneralManager;

        if (!Enum.IsDefined(input.Role)) return Problem(400, "סוג משתמש לא תקין");
        if (!isGm && (input.Role == UserRole.GeneralManager || existing?.Role == UserRole.GeneralManager))
            return Problem(403, "רק מנהל כללי יכול להגדיר מנהל כללי");

        if (existing is not null && existing.Id == me.Id)
        {
            if (!input.IsActive) return Problem(400, "לא ניתן להשבית את המשתמש שלך");
            if (input.Role != existing.Role) return Problem(400, "לא ניתן לשנות את סוג המשתמש שלך");
        }

        var branchKeys = structure.CurrentValue.Branches.Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var badBranch = (input.BranchKeys ?? new()).FirstOrDefault(k => !branchKeys.Contains(k));
        if (badBranch is not null) return Problem(400, $"סניף לא מוכר: {badBranch}");

        var badScreen = (input.AllowedScreens ?? new()).FirstOrDefault(s => !Screens.All.Contains(s));
        if (badScreen is not null) return Problem(400, $"מסך לא מוכר: {badScreen}");

        if (input.Role == UserRole.BranchManager && (input.BranchKeys is null || input.BranchKeys.Count == 0))
            return Problem(400, "יש לבחור לפחות סניף אחד למנהל סניף");

        return null;
    }

    private void Apply(AppUser user, UserInput input, DateTimeOffset now)
    {
        var branchKeys = structure.CurrentValue.Branches.Select(f => f.Key).ToList();
        user.DisplayName = string.IsNullOrWhiteSpace(input.DisplayName) ? null : input.DisplayName.Trim();
        user.Role = input.Role;
        user.IsActive = input.IsActive;
        user.UpdatedAt = now;

        var screens = input.AllowedScreens;
        var branches = (input.BranchKeys ?? new())
            .Select(k => branchKeys.First(f => string.Equals(f, k, StringComparison.OrdinalIgnoreCase)))
            .Distinct()
            .ToList();

        switch (input.Role)
        {
            case UserRole.FinanceOfficer:
                user.AllowedScreens = (screens ?? Screens.All.ToList()).Where(Screens.All.Contains).Distinct().ToList();
                user.BranchKeys = branches;
                break;
            case UserRole.BranchManager:
                user.AllowedScreens = (screens ?? Screens.BranchManagerAllowed.ToList()).Where(Screens.BranchManagerAllowed.Contains).Distinct().ToList();
                user.BranchKeys = branches;
                break;
            default:
                // General managers see everything and user managers only the admin screens.
                user.AllowedScreens = new();
                user.BranchKeys = new();
                break;
        }
    }

    private static string Normalize(string email) => email.Trim().ToLowerInvariant();

    private ObjectResult Problem(int status, string title)
    {
        if (status == 403) HttpContext.Audit(AccessEvents.AdminRuleViolation, title);
        return StatusCode(status, new ProblemDetails { Status = status, Title = title });
    }

    private static UserDto ToDto(AppUser u) =>
        new(u.Id, u.Email, u.DisplayName, u.Role, u.IsActive, u.AllowedScreens, u.BranchKeys, u.CreatedAt, u.LastLoginAt);
}
