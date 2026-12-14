using Microsoft.EntityFrameworkCore;
using StoreChain.Dashboards.Api.Logging;

namespace StoreChain.Dashboards.Api.Data;

public enum UserRole
{
    GeneralManager,
    BranchManager,
    FinanceOfficer,
    UserManager,
}

public static class Screens
{
    public const string Macro = "macro";
    public const string Branches = "branches";
    public const string BranchCard = "branchCard";

    public static readonly string[] All = { Macro, Branches, BranchCard };

    /// <summary>Screens a branch manager may be given. The macro screen shows chain-wide data.</summary>
    public static readonly string[] BranchManagerAllowed = { Branches, BranchCard };

    public static readonly Dictionary<string, string> Labels = new()
    {
        [Macro] = "מבט ניהולי מאקרו",
        [Branches] = "תצוגת סניפים",
        [BranchCard] = "כרטיס סניף",
    };
}

public class AppUser
{
    public Guid Id { get; set; }
    /// <summary>Stored lower-case; the sign-in identity is matched by e-mail.</summary>
    public string Email { get; set; } = "";
    public string? DisplayName { get; set; }
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Screens for branch managers and budget officers (ignored for other roles).</summary>
    public List<string> AllowedScreens { get; set; } = new();

    /// <summary>Branch keys the user may see. For budget officers an empty list means all branches.</summary>
    public List<string> BranchKeys { get; set; } = new();

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
}

/// <summary>Persisted copy of the budget tree so a restart does not refetch it.</summary>
public class BudgetSnapshotEntity
{
    public int Id { get; set; }
    public int TreeNo { get; set; }
    public DateTimeOffset FetchedAt { get; set; }
    public string Source { get; set; } = "";
    public string Payload { get; set; } = "";
}

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<BudgetSnapshotEntity> BudgetSnapshots => Set<BudgetSnapshotEntity>();
    public DbSet<ErrorLogEntity> ErrorLogs => Set<ErrorLogEntity>();
    public DbSet<AccessLogEntity> AccessLogs => Set<AccessLogEntity>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AppUser>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Email).HasColumnName("email").HasMaxLength(320).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(200);
            e.Property(x => x.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(40);
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.AllowedScreens).HasColumnName("allowed_screens");
            e.Property(x => x.BranchKeys).HasColumnName("branch_keys");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            e.Property(x => x.LastLoginAt).HasColumnName("last_login_at");
        });

        b.Entity<BudgetSnapshotEntity>(e =>
        {
            e.ToTable("budget_snapshots");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.TreeNo).HasColumnName("tree_no");
            e.HasIndex(x => x.TreeNo).IsUnique();
            e.Property(x => x.FetchedAt).HasColumnName("fetched_at");
            e.Property(x => x.Source).HasColumnName("source").HasMaxLength(50);
            e.Property(x => x.Payload).HasColumnName("payload");
        });

        b.Entity<ErrorLogEntity>(e =>
        {
            e.ToTable("error_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Timestamp).HasColumnName("timestamp");
            e.HasIndex(x => x.Timestamp);
            e.Property(x => x.Level).HasColumnName("level").HasMaxLength(20);
            e.Property(x => x.Source).HasColumnName("source").HasMaxLength(20);
            e.Property(x => x.Category).HasColumnName("category").HasMaxLength(210);
            e.Property(x => x.Message).HasColumnName("message");
            e.Property(x => x.Details).HasColumnName("details");
            e.Property(x => x.Path).HasColumnName("path");
            e.Property(x => x.Method).HasColumnName("method").HasMaxLength(10);
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.UserEmail).HasColumnName("user_email").HasMaxLength(320);
            e.Property(x => x.TraceId).HasColumnName("trace_id").HasMaxLength(100);
            e.HasIndex(x => x.TraceId);
            e.Property(x => x.Ip).HasColumnName("ip").HasMaxLength(60);
            e.Property(x => x.UserAgent).HasColumnName("user_agent");
        });

        b.Entity<AccessLogEntity>(e =>
        {
            e.ToTable("access_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Timestamp).HasColumnName("timestamp");
            e.HasIndex(x => x.Timestamp);
            e.Property(x => x.Event).HasColumnName("event").HasMaxLength(40);
            e.Property(x => x.StatusCode).HasColumnName("status_code");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.UserEmail).HasColumnName("user_email").HasMaxLength(320);
            e.Property(x => x.Role).HasColumnName("role").HasMaxLength(40);
            e.Property(x => x.Path).HasColumnName("path");
            e.Property(x => x.Method).HasColumnName("method").HasMaxLength(10);
            e.Property(x => x.Detail).HasColumnName("detail");
            e.Property(x => x.Ip).HasColumnName("ip").HasMaxLength(60);
            e.Property(x => x.UserAgent).HasColumnName("user_agent");
        });
    }
}
