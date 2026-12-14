using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StoreChain.Dashboards.Api.Auth;
using StoreChain.Dashboards.Api.Dashboards;
using StoreChain.Dashboards.Api.Data;
using StoreChain.Dashboards.Api.Logging;
using StoreChain.Dashboards.Api.Options;

namespace StoreChain.Dashboards.Api.Controllers;

public sealed record AuthConfigDto(string? GoogleClientId, string? MicrosoftClientId, string MicrosoftTenant, bool DevLogin);
public sealed record GoogleLoginRequest(string Credential);
public sealed record MicrosoftLoginRequest(string IdToken);
public sealed record DevLoginRequest(string Email);
public sealed record MeDto(Guid Id, string Email, string? Name, UserRole Role, IReadOnlyList<string> Screens,
    IReadOnlyList<string>? Branches, bool CanAdmin, bool CanRefresh, bool CanViewErrorLogs, bool CanViewAccessLogs,
    List<BranchRef> BranchOptions);
public sealed record LoginResponse(string Token, DateTimeOffset ExpiresAt, MeDto User);

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    AppDbContext db,
    ExternalIdentityValidator validator,
    TokenService tokens,
    AccessService access,
    IOptions<AuthOptions> options,
    IOptionsMonitor<BudgetStructureOptions> structure,
    ILogger<AuthController> log) : ControllerBase
{
    [HttpGet("config")]
    [AllowAnonymous]
    public AuthConfigDto Config()
    {
        var o = options.Value;
        return new AuthConfigDto(
            string.IsNullOrWhiteSpace(o.GoogleClientId) ? null : o.GoogleClientId,
            string.IsNullOrWhiteSpace(o.MicrosoftClientId) ? null : o.MicrosoftClientId,
            string.IsNullOrWhiteSpace(o.MicrosoftTenant) ? "common" : o.MicrosoftTenant,
            o.EnableDevLogin);
    }

    [HttpPost("google")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Google(GoogleLoginRequest req) =>
        await SignIn(() => validator.ValidateGoogleAsync(req.Credential));

    [HttpPost("microsoft")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Microsoft(MicrosoftLoginRequest req, CancellationToken ct) =>
        await SignIn(() => validator.ValidateMicrosoftAsync(req.IdToken, ct));

    /// <summary>Development only: signs in by e-mail without an identity provider.</summary>
    [HttpPost("dev")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Dev(DevLoginRequest req)
    {
        if (!options.Value.EnableDevLogin) return NotFound();
        return await SignIn(() => Task.FromResult(new ExternalIdentity("dev", req.Email, null)));
    }

    [HttpGet("me")]
    [Authorize]
    [Access]
    public MeDto Me() => ToDto(HttpContext.Access());

    private async Task<ActionResult<LoginResponse>> SignIn(Func<Task<ExternalIdentity>> validate)
    {
        ExternalIdentity identity;
        try
        {
            identity = await validate();
        }
        catch (ExternalAuthException ex)
        {
            HttpContext.Audit(AccessEvents.LoginFailed, ex.Message);
            return Unauthorized(new ProblemDetails { Status = 401, Title = ex.Message });
        }

        var email = identity.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is null || !user.IsActive)
        {
            log.LogInformation("Sign-in refused for an unknown or inactive user via {Provider}", identity.Provider);
            HttpContext.Audit(AccessEvents.LoginRefused,
                user is null ? $"כתובת שאינה רשומה במערכת ({identity.Provider})" : $"משתמש מושבת ({identity.Provider})",
                email);
            return StatusCode(403, new ProblemDetails
            {
                Status = 403,
                Title = "המשתמש אינו מורשה",
                Detail = $"החשבון {email} אינו רשום במערכת או שאינו פעיל. פנו למנהל המשתמשים.",
            });
        }

        user.LastLoginAt = DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(user.DisplayName) && !string.IsNullOrWhiteSpace(identity.Name))
            user.DisplayName = identity.Name;
        await db.SaveChangesAsync();
        access.Invalidate(user.Id);

        var (token, expires) = tokens.Issue(user);
        return new LoginResponse(token, expires, ToDto(access.Build(user)));
    }

    private MeDto ToDto(UserAccess a) =>
        new(a.Id, a.Email, a.Name, a.Role, a.Screens, a.Branches, a.CanAdmin, a.CanRefresh, a.CanViewErrorLogs, a.CanViewAccessLogs,
            a.Screens.Count == 0
                ? new List<BranchRef>()
                : structure.CurrentValue.Branches.Where(f => a.CanSeeBranch(f.Key)).Select(f => new BranchRef(f.Key, f.Name)).ToList());
}
