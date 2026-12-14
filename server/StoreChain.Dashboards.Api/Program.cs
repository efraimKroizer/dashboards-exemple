using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using StoreChain.Dashboards.Api.Auth;
using StoreChain.Dashboards.Api.Budget;
using StoreChain.Dashboards.Api.Dashboards;
using StoreChain.Dashboards.Api.Controllers;
using StoreChain.Dashboards.Api.Data;
using StoreChain.Dashboards.Api.Logging;
using StoreChain.Dashboards.Api.Options;

var builder = WebApplication.CreateBuilder(args);

// The account → unit mapping is kept in its own file so it can be maintained without code changes.
builder.Configuration.AddJsonFile("budget-structure.json", optional: false, reloadOnChange: true);
// Environment variables are added again so they can also override the structure file.
builder.Configuration.AddEnvironmentVariables();

builder.Services.Configure<BudgetApiOptions>(builder.Configuration.GetSection(BudgetApiOptions.Section));
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection(AuthOptions.Section));
builder.Services.Configure<BudgetStructureOptions>(builder.Configuration.GetSection(BudgetStructureOptions.Section));
builder.Services.Configure<LogStoreOptions>(builder.Configuration.GetSection(LogStoreOptions.Section));

// Error and access logs: queued in memory and written to the database in the background.
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<LogQueue>();
builder.Services.AddSingleton<ClientReportLimiter>();
builder.Services.AddHostedService<LogWriterService>();
builder.Logging.Services.AddSingleton<ILoggerProvider, DbLoggerProvider>();

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));

builder.Services.AddMemoryCache();

// Budget data
builder.Services.AddHttpClient<ApiBudgetTreeSource>((sp, http) =>
{
    var o = sp.GetRequiredService<IOptions<BudgetApiOptions>>().Value;
    http.Timeout = TimeSpan.FromSeconds(Math.Max(5, o.TimeoutSeconds));
});
builder.Services.AddScoped<SampleBudgetTreeSource>();
builder.Services.AddScoped<IBudgetTreeSource>(sp =>
    sp.GetRequiredService<IOptions<BudgetApiOptions>>().Value.UseSampleData
        ? sp.GetRequiredService<SampleBudgetTreeSource>()
        : sp.GetRequiredService<ApiBudgetTreeSource>());
builder.Services.AddSingleton<BudgetCacheService>();
builder.Services.AddSingleton<DashboardService>();

// Auth
var authOptions = builder.Configuration.GetSection(AuthOptions.Section).Get<AuthOptions>() ?? new AuthOptions();
builder.Services.AddSingleton<ExternalIdentityValidator>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddScoped<AccessService>();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = authOptions.JwtIssuer,
            ValidAudience = TokenService.Audience,
            IssuerSigningKey = TokenService.SigningKey(authOptions),
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "email",
            RoleClaimType = "role",
        };
        // Record why a token was refused, for the access log.
        o.Events = new JwtBearerEvents
        {
            OnChallenge = ctx =>
            {
                var failure = ctx.AuthenticateFailure;
                if (failure is SecurityTokenExpiredException)
                    ctx.HttpContext.Audit(AccessEvents.ExpiredToken, "פג תוקף אסימון ההתחברות");
                else if (failure is not null)
                    ctx.HttpContext.Audit(AccessEvents.InvalidToken, failure.GetType().Name + ": " + failure.Message);
                else
                    ctx.HttpContext.Audit(AccessEvents.MissingToken, "בקשה ללא אסימון התחברות");
                return Task.CompletedTask;
            },
        };
    });
builder.Services.AddAuthorization();

builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();

// Browser error reports may come from signed-out users, so they are limited per IP address.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(LogsController.ClientRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, builder.Configuration.GetValue($"{LogStoreOptions.Section}:ClientReportsPerMinute", 20)),
            Window = TimeSpan.FromMinutes(1),
        }));
});

var app = builder.Build();

app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, title) = error switch
    {
        BudgetSourceException e => (StatusCodes.Status502BadGateway, "שגיאה בקבלת נתוני התקציב: " + e.Message),
        HttpRequestException or TaskCanceledException => (StatusCodes.Status502BadGateway, "שרת נתוני התקציב אינו זמין"),
        _ => (StatusCodes.Status500InternalServerError, "שגיאה בשרת"),
    };
    // The exception itself is already in the error log (ASP.NET Core logs it); the trace id lets a user's report be matched to it.
    context.Response.StatusCode = status;
    var problem = new ProblemDetails { Status = status, Title = title };
    problem.Extensions["traceId"] = LogQueue.TraceId(context);
    await context.Response.WriteAsJsonAsync(problem);
}));
app.UseMiddleware<AccessAuditMiddleware>();

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
// Unknown /api routes are 404s; everything else is an Angular route.
app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

await InitializeDatabaseAsync(app);
app.Run();

static async Task InitializeDatabaseAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var log = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    await db.Database.MigrateAsync();

    // Bootstrap: make sure the configured administrators exist so someone can sign in to a fresh database.
    var admins = scope.ServiceProvider.GetRequiredService<IOptions<AuthOptions>>().Value.BootstrapAdmins;
    foreach (var raw in admins.Where(a => !string.IsNullOrWhiteSpace(a)))
    {
        var email = raw.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email)) continue;
        var now = DateTimeOffset.UtcNow;
        db.Users.Add(new AppUser
        {
            Id = Guid.NewGuid(),
            Email = email,
            Role = UserRole.GeneralManager,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        });
        log.LogInformation("Created bootstrap general manager");
    }
    await db.SaveChangesAsync();
}
