using Microsoft.Extensions.Options;
using StoreChain.Dashboards.Api.Budget;
using StoreChain.Dashboards.Api.Options;

namespace StoreChain.Dashboards.Api.Dashboards;

/// <summary>Builds the three dashboards from the cached budget tree and the account mapping in budget-structure.json.</summary>
public sealed class DashboardService(BudgetCacheService cache, IOptionsMonitor<BudgetStructureOptions> structure)
{
    private static readonly TimeZoneInfo Israel = FindIsraelZone();

    private BudgetStructureOptions S => structure.CurrentValue;

    public IReadOnlyList<UnitDef> Branches => S.Branches;

    public async Task<DataMeta> GetMetaAsync(CancellationToken ct)
    {
        var tree = await cache.GetAsync(ct);
        return Meta(tree);
    }

    // ---------------- Dashboard 1: macro ----------------

    public async Task<MacroDashboard> GetMacroAsync(IReadOnlySet<string>? allowedBranches, CancellationToken ct)
    {
        var tree = await cache.GetAsync(ct);
        var meta = Meta(tree);
        var s = S;

        var incomeT = tree.Of(s.IncomeRoot);
        var expenseT = tree.Of(s.ExpenseRoot);
        var income = A(incomeT);
        var expense = A(expenseT);
        var fixedAssets = tree.IsUnder(s.FixedAssetsAccount, s.ExpenseRoot) ? A(tree.Of(s.FixedAssetsAccount)) : Amount.Zero;

        // Units
        var branchUnits = s.Branches.Select(f => Unit(tree, f)).ToList();
        var kioskUnits = s.Kiosks.Select(f => Unit(tree, f)).ToList();
        var divisionUnits = s.Divisions.Select(f => Unit(tree, f)).ToList();

        // Unassigned → "other activity"
        var allUnits = branchUnits.Concat(kioskUnits).Concat(divisionUnits).ToList();
        var assignedExpense = Sum(allUnits.Select(u => u.Expense));
        var assignedOwnIncome = Sum(allUnits.Select(u => u.OwnIncome));
        // Head-office income attributed to a branch counts toward that branch, not toward head office.
        var attributedAccounts = s.Branches.SelectMany(f => f.RebateAccounts.Concat(f.MarketingCoopAccounts)).Distinct().ToList();
        var headOfficeTotal = A(tree.Of(s.HeadOfficeIncomeAccount));
        var headOffice = headOfficeTotal - A(tree.Of(attributedAccounts.Where(a => tree.IsUnder(a, s.HeadOfficeIncomeAccount))));
        var attributedOutsideHeadOffice = A(tree.Of(attributedAccounts.Where(a => !tree.IsUnder(a, s.HeadOfficeIncomeAccount))));

        var staffExpense = expense - assignedExpense - fixedAssets;
        var staffIncome = income - assignedOwnIncome - headOfficeTotal - attributedOutsideHeadOffice;

        var unassigned = new List<UnassignedRow>
        {
            new("מטה ותפעול", staffExpense, staffIncome),
            new("רכוש קבוע", fixedAssets, Amount.Zero),
            new("הכנסות מטה מרכזיות", Amount.Zero, headOffice),
        };

        var branchesSeg = Segment("branches", "סניפים", branchUnits, new());
        var kiosksSeg = Segment("kiosks", "דוכנים ונקודות מכירה", kioskUnits, new());
        var otherSeg = Segment("other", "פעילות נוספת", divisionUnits, unassigned);

        var branchesFiltered = false;
        if (allowedBranches is not null)
        {
            branchesSeg = branchesSeg with { Units = branchesSeg.Units.Where(u => allowedBranches.Contains(u.Key)).ToList() };
            branchesFiltered = true;
        }

        return new MacroDashboard(
            meta,
            income,
            expense,
            fixedAssets,
            Monthly(incomeT, expenseT, meta),
            IncomeSources(tree, income),
            new List<MacroSegment> { Sorted(branchesSeg), Sorted(kiosksSeg), Sorted(otherSeg) },
            branchesFiltered);
    }

    private List<NamedAmount> IncomeSources(BudgetTree tree, Amount totalIncome)
    {
        var s = S;
        var result = new List<NamedAmount>();
        foreach (var g in s.IncomeSources)
        {
            var amount = g.OwnIncome
                ? Sum(s.Branches.Concat(s.Kiosks).Concat(s.Divisions).Select(u => A(tree.Of(u.IncomeAccount))))
                : A(tree.Of(g.Accounts));
            result.Add(new NamedAmount(g.Name, amount));
        }

        var rest = totalIncome - Sum(result.Select(r => r.Amount));
        if (Math.Abs(rest.Planned) >= 1 || Math.Abs(rest.Actual) >= 1) result.Add(new NamedAmount("אחר", rest));
        return result;
    }

    private static MacroSegment Segment(string key, string title, List<SegmentUnit> units, List<UnassignedRow> unassigned)
    {
        var rebates = units.Any(u => u.Rebates is not null) ? Sum(units.Select(u => u.Rebates ?? Amount.Zero)) : null;
        var marketingCoop = units.Any(u => u.MarketingCoop is not null) ? Sum(units.Select(u => u.MarketingCoop ?? Amount.Zero)) : null;
        var own = Sum(units.Select(u => u.OwnIncome));
        return new MacroSegment(
            key,
            title,
            Sum(units.Select(u => u.Expense)) + Sum(unassigned.Select(u => u.Expense)),
            Sum(units.Select(u => u.Income)) + Sum(unassigned.Select(u => u.Income)),
            own,
            rebates,
            marketingCoop,
            units,
            unassigned);
    }

    private static MacroSegment Sorted(MacroSegment seg) =>
        seg with { Units = seg.Units.OrderByDescending(u => u.Expense.Actual).ThenByDescending(u => u.Expense.Planned).ToList() };

    private static SegmentUnit Unit(BudgetTree tree, UnitDef def)
    {
        var expense = A(tree.Of(def.ExpenseAccount));
        var own = A(tree.Of(def.IncomeAccount));
        Amount? rebates = def.RebateAccounts.Count > 0 ? A(tree.Of(def.RebateAccounts)) : null;
        Amount? marketingCoop = def.MarketingCoopAccounts.Count > 0 ? A(tree.Of(def.MarketingCoopAccounts)) : null;
        return new SegmentUnit(def.Key, def.Name, expense, own, rebates, marketingCoop,
            own + (rebates ?? Amount.Zero) + (marketingCoop ?? Amount.Zero));
    }

    // ---------------- Dashboard 2: branches ----------------

    public async Task<BranchesDashboard> GetBranchesAsync(IReadOnlySet<string>? allowedBranches, CancellationToken ct)
    {
        var tree = await cache.GetAsync(ct);
        var branches = S.Branches
            .Where(f => allowedBranches is null || allowedBranches.Contains(f.Key))
            .Select(f => BranchSummary(tree, f))
            .ToList();
        return new BranchesDashboard(Meta(tree), branches);
    }

    private static BranchSummary BranchSummary(BudgetTree tree, UnitDef def)
    {
        var u = Unit(tree, def);
        var expenseT = tree.Of(def.ExpenseAccount);
        return new BranchSummary(def.Key, def.Name, def.ExpenseAccount, def.IncomeAccount, u.Expense, u.OwnIncome,
            u.Rebates, u.MarketingCoop, u.Income, R(expenseT.ReservedSum), R(expenseT.OpenRequirementsSum));
    }

    // ---------------- Dashboard 3: branch card ----------------

    /// <returns>Null when the branch key is unknown.</returns>
    public async Task<BranchCard?> GetBranchCardAsync(string key, IReadOnlySet<string>? allowedBranches, CancellationToken ct)
    {
        var def = S.Branches.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase));
        if (def is null) return null;

        var tree = await cache.GetAsync(ct);
        var meta = Meta(tree);
        var summary = BranchSummary(tree, def);

        var activities = Group(tree.Leaves(def.IncomeAccount), S.IncomeActivities, S.DefaultIncomeActivity)
            .OrderByDescending(g => g.Amount.Actual).ThenByDescending(g => g.Amount.Planned)
            .ToList();
        var categories = Group(tree.Leaves(def.ExpenseAccount), S.ExpenseCategories, S.DefaultExpenseCategory);

        var incomeT = new Totals();
        incomeT.Add(tree.Of(def.IncomeAccount));
        incomeT.Add(tree.Of(def.RebateAccounts));
        incomeT.Add(tree.Of(def.MarketingCoopAccounts));

        var accessible = S.Branches
            .Where(f => allowedBranches is null || allowedBranches.Contains(f.Key))
            .Select(f => new BranchRef(f.Key, f.Name))
            .ToList();

        return new BranchCard(meta, summary, activities, categories, Monthly(incomeT, tree.Of(def.ExpenseAccount), meta), accessible);
    }

    /// <summary>Groups leaf accounts by the first rule whose keyword occurs in the account name.</summary>
    private static List<GroupAmount> Group(IEnumerable<BudgetRow> leaves, List<KeywordRule> rules, string fallback)
    {
        var buckets = new Dictionary<string, List<ItemAmount>>();
        foreach (var leaf in leaves)
        {
            var rule = rules.FirstOrDefault(r => r.Keywords.Any(k => leaf.AccountName.Contains(k, StringComparison.OrdinalIgnoreCase)));
            var name = rule?.Name ?? fallback;
            if (!buckets.TryGetValue(name, out var list)) buckets[name] = list = new();
            list.Add(new ItemAmount(leaf.AccountNo, leaf.AccountName.Trim(), RowAmount(leaf)));
        }

        int Order(string name)
        {
            var ix = rules.FindIndex(r => r.Name == name);
            if (ix < 0) return 10_000;
            var r = rules[ix];
            return r.ShowLast ? 5_000 + ix : (r.DisplayOrder ?? 100 + ix);
        }

        return buckets
            .OrderBy(b => Order(b.Key))
            .Select(b =>
            {
                var items = b.Value
                    .OrderByDescending(i => i.Amount.Actual).ThenByDescending(i => i.Amount.Planned).ThenBy(i => i.Code)
                    .ToList();
                return new GroupAmount(b.Key, Sum(items.Select(i => i.Amount)), items);
            })
            .ToList();
    }

    // ---------------- helpers ----------------

    private static DataMeta Meta(BudgetTree tree)
    {
        var snapshot = tree.Snapshot;
        var dataDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(snapshot.FetchedAt, Israel).DateTime);
        var year = tree.Year;

        double pace;
        int months;
        if (year < dataDate.Year) { pace = 1; months = 12; }
        else if (year > dataDate.Year) { pace = 0; months = 0; }
        else
        {
            var days = DateTime.IsLeapYear(year) ? 366 : 365;
            pace = Math.Round((double)dataDate.DayOfYear / days, 4);
            months = dataDate.Month;
        }

        return new DataMeta(snapshot.FetchedAt, snapshot.Source, year, dataDate, pace, months);
    }

    private static MonthlySeries Monthly(Totals income, Totals expense, DataMeta meta)
    {
        decimal?[] Actual(decimal[] values) =>
            values.Select((v, i) => i < meta.MonthsWithData ? R(v) : (decimal?)null).ToArray();

        return new MonthlySeries(
            income.Planned.Select(R).ToArray(),
            Actual(income.Executed),
            expense.Planned.Select(R).ToArray(),
            Actual(expense.Executed));
    }

    private static Amount A(Totals t) => new(R(t.PlannedSum), R(t.ExecutedSum));

    private static Amount RowAmount(BudgetRow r) => new(R(r.Planned.Sum()), R(r.Executed.Sum()));

    private static Amount Sum(IEnumerable<Amount> amounts) => amounts.Aggregate(Amount.Zero, (a, b) => a + b);

    private static decimal R(decimal v) => Math.Round(v, 2);

    private static TimeZoneInfo FindIsraelZone()
    {
        foreach (var id in new[] { "Asia/Jerusalem", "Israel Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
        }
        return TimeZoneInfo.Utc;
    }
}
