namespace StoreChain.Dashboards.Api.Options;

/// <summary>Settings for the ERP budget-tree API.</summary>
public sealed class BudgetApiOptions
{
    public const string Section = "BudgetApi";

    public string BaseUrl { get; set; } = "https://erp.example.com/api/v1/budget-tree";
    public string ApiKey { get; set; } = "";
    public int TreeNo { get; set; } = 1;
    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>How long a fetched budget tree is kept before it is fetched again.</summary>
    public int CacheHours { get; set; } = 24;

    /// <summary>When true the data is read from <see cref="SampleDataPath"/> instead of the API (CSV or JSON).</summary>
    public bool UseSampleData { get; set; }
    public string SampleDataPath { get; set; } = "SampleData/budget-tree.tsv";
}

public sealed class LogStoreOptions
{
    public const string Section = "LogStore";

    public int ErrorRetentionDays { get; set; } = 90;
    public int AccessRetentionDays { get; set; } = 180;
    /// <summary>Lowest level of this application's own log entries that is stored (other libraries: Error).</summary>
    public LogLevel AppMinimumLevel { get; set; } = LogLevel.Warning;
    /// <summary>Error / route reports a browser (per IP address) may send each minute.</summary>
    public int ClientReportsPerMinute { get; set; } = 20;
    /// <summary>Browser error reports accepted per hour from all users together.</summary>
    public int ClientReportsPerHourTotal { get; set; } = 60;
}

public sealed class AuthOptions
{
    public const string Section = "Auth";

    public string JwtSigningKey { get; set; } = "";
    public string JwtIssuer { get; set; } = "storechain-dashboards";
    public int JwtLifetimeHours { get; set; } = 12;

    public string GoogleClientId { get; set; } = "";
    public string MicrosoftClientId { get; set; } = "";
    /// <summary>"common", "organizations" or a tenant id.</summary>
    public string MicrosoftTenant { get; set; } = "common";

    /// <summary>Allows signing in by e-mail only. Never enable outside development.</summary>
    public bool EnableDevLogin { get; set; }

    /// <summary>E-mails created as general managers on startup when they do not exist yet.</summary>
    public List<string> BootstrapAdmins { get; set; } = new();
}

/// <summary>
/// Maps budget-tree accounts to business units (branches, kiosks, other divisions),
/// income-source groups, expense categories and income activities.
/// Loaded from budget-structure.json so it can be maintained without code changes.
/// </summary>
public sealed class BudgetStructureOptions
{
    public const string Section = "BudgetStructure";

    public string IncomeRoot { get; set; } = "80";
    public string ExpenseRoot { get; set; } = "90";
    public string FixedAssetsAccount { get; set; } = "300";
    /// <summary>Income booked centrally at head office (supplier rebates, marketing participation, rent, franchise fees…).</summary>
    public string HeadOfficeIncomeAccount { get; set; } = "880";

    public List<UnitDef> Branches { get; set; } = new();
    public List<UnitDef> Kiosks { get; set; } = new();
    public List<UnitDef> Divisions { get; set; } = new();

    public List<SourceGroupDef> IncomeSources { get; set; } = new();

    public List<KeywordRule> ExpenseCategories { get; set; } = new();
    public string DefaultExpenseCategory { get; set; } = "אחר";
    public List<KeywordRule> IncomeActivities { get; set; } = new();
    public string DefaultIncomeActivity { get; set; } = "הכנסות אחרות";
}

public sealed class UnitDef
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string ExpenseAccount { get; set; } = "";
    public string IncomeAccount { get; set; } = "";

    /// <summary>Supplier-rebate accounts attributed to this unit. Empty = not attributed (shown as "—").</summary>
    public List<string> RebateAccounts { get; set; } = new();

    /// <summary>Supplier marketing-participation accounts attributed to this unit. Empty = not attributed (shown as "—").</summary>
    public List<string> MarketingCoopAccounts { get; set; } = new();
}

public sealed class SourceGroupDef
{
    public string Name { get; set; } = "";
    public List<string> Accounts { get; set; } = new();
    /// <summary>When true the group is the sum of every unit's own-income account.</summary>
    public bool OwnIncome { get; set; }
}

public sealed class KeywordRule
{
    public string Name { get; set; } = "";
    public List<string> Keywords { get; set; } = new();
    /// <summary>Matched in its listed order but displayed after the other groups (e.g. internal refunds).</summary>
    public bool ShowLast { get; set; }
    /// <summary>Display position; rules are matched in list order but shown by this value (then list order).</summary>
    public int? DisplayOrder { get; set; }
}
