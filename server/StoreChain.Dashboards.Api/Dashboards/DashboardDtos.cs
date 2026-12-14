namespace StoreChain.Dashboards.Api.Dashboards;

/// <summary>Planned (budget) and actual (execution) for the year, in ₪.</summary>
public sealed record Amount(decimal Planned, decimal Actual)
{
    public static readonly Amount Zero = new(0, 0);
    public static Amount operator +(Amount a, Amount b) => new(a.Planned + b.Planned, a.Actual + b.Actual);
    public static Amount operator -(Amount a, Amount b) => new(a.Planned - b.Planned, a.Actual - b.Actual);
}

/// <param name="Pace">Share of the year that has passed at the data date (0–1).</param>
/// <param name="MonthsWithData">Months of the budget year with actuals (1–12).</param>
public sealed record DataMeta(DateTimeOffset FetchedAt, string Source, int Year, DateOnly DataDate, double Pace, int MonthsWithData);

/// <summary>Per-month values (not cumulative). Actuals are null for months that have not happened yet.</summary>
public sealed record MonthlySeries(decimal[] IncomePlanned, decimal?[] IncomeActual, decimal[] ExpensePlanned, decimal?[] ExpenseActual);

public sealed record NamedAmount(string Name, Amount Amount);

/// <param name="Rebates">Null when no donation account is attributed to the unit.</param>
/// <param name="MarketingCoop">Null when no marketingCoop account is attributed to the unit.</param>
public sealed record SegmentUnit(string Key, string Name, Amount Expense, Amount OwnIncome, Amount? Rebates, Amount? MarketingCoop, Amount Income);

/// <summary>Income or expense not attributed to any unit; shown under "other activity".</summary>
public sealed record UnassignedRow(string Name, Amount Expense, Amount Income);

public sealed record MacroSegment(
    string Key,
    string Title,
    Amount Expense,
    Amount Income,
    Amount OwnIncome,
    Amount? Rebates,
    Amount? MarketingCoop,
    List<SegmentUnit> Units,
    List<UnassignedRow> Unassigned);

public sealed record MacroDashboard(
    DataMeta Meta,
    Amount Income,
    Amount Expense,
    Amount FixedAssets,
    MonthlySeries Monthly,
    List<NamedAmount> IncomeSources,
    List<MacroSegment> Segments,
    // True when the branch table shows only the branches the user may see.
    bool BranchesFiltered);

public sealed record BranchSummary(
    string Key,
    string Name,
    string ExpenseAccount,
    string IncomeAccount,
    Amount Expense,
    Amount OwnIncome,
    Amount? Rebates,
    Amount? MarketingCoop,
    Amount Income,
    decimal Reserved,
    decimal OpenRequirements);

public sealed record BranchesDashboard(DataMeta Meta, List<BranchSummary> Branches);

public sealed record ItemAmount(string Code, string Name, Amount Amount);

public sealed record GroupAmount(string Name, Amount Amount, List<ItemAmount> Items);

public sealed record BranchRef(string Key, string Name);

public sealed record BranchCard(
    DataMeta Meta,
    BranchSummary Branch,
    List<GroupAmount> Activities,
    List<GroupAmount> ExpenseCategories,
    MonthlySeries Monthly,
    List<BranchRef> AccessibleBranches);
