namespace StoreChain.Dashboards.Api.Budget;

/// <summary>Monthly totals of an account subtree.</summary>
public sealed class Totals
{
    public static readonly Totals Zero = new();

    public decimal[] Planned { get; } = new decimal[12];
    public decimal[] Executed { get; } = new decimal[12];
    public decimal[] Reserved { get; } = new decimal[12];
    public decimal[] OpenRequirements { get; } = new decimal[12];

    public decimal PlannedSum => Planned.Sum();
    public decimal ExecutedSum => Executed.Sum();
    public decimal ReservedSum => Reserved.Sum();
    public decimal OpenRequirementsSum => OpenRequirements.Sum();

    public void Add(BudgetRow r, decimal sign = 1)
    {
        for (var m = 0; m < 12; m++)
        {
            Planned[m] += sign * r.Planned[m];
            Executed[m] += sign * r.Executed[m];
            Reserved[m] += sign * r.Reserved[m];
            OpenRequirements[m] += sign * r.OpenRequirements[m];
        }
    }

    public void Add(Totals t, decimal sign = 1)
    {
        for (var m = 0; m < 12; m++)
        {
            Planned[m] += sign * t.Planned[m];
            Executed[m] += sign * t.Executed[m];
            Reserved[m] += sign * t.Reserved[m];
            OpenRequirements[m] += sign * t.OpenRequirements[m];
        }
    }

    public static Totals Sum(IEnumerable<Totals> items)
    {
        var t = new Totals();
        foreach (var i in items) t.Add(i);
        return t;
    }
}

/// <summary>
/// The budget tree indexed by account. Totals are always computed from the leaves:
/// in the source, group rows under "expenses" carry negative signs while their leaves are positive,
/// so summing leaves gives every subtree as a positive amount.
/// </summary>
public sealed class BudgetTree
{
    private readonly Dictionary<string, BudgetRow> _rows = new();
    private readonly Dictionary<string, List<BudgetRow>> _children = new();
    private readonly Dictionary<string, Totals> _totals = new();

    public BudgetSnapshot Snapshot { get; }

    public BudgetTree(BudgetSnapshot snapshot)
    {
        Snapshot = snapshot;
        foreach (var r in snapshot.Rows)
        {
            if (!_rows.TryAdd(r.AccountNo, r)) continue;
            if (!_children.TryGetValue(r.ParentAccountNo, out var list)) _children[r.ParentAccountNo] = list = new();
            list.Add(r);
        }
    }

    public int Year => Snapshot.Rows.Where(r => r.Year > 0).Select(r => r.Year).DefaultIfEmpty(DateTime.Today.Year).Max();

    public BudgetRow? Find(string accountNo) => _rows.GetValueOrDefault(accountNo);

    public IReadOnlyList<BudgetRow> Children(string accountNo) =>
        _children.TryGetValue(accountNo, out var list) ? list : Array.Empty<BudgetRow>();

    /// <summary>Leaf accounts under <paramref name="accountNo"/> (the account itself if it is a leaf).</summary>
    public IEnumerable<BudgetRow> Leaves(string accountNo)
    {
        if (!_rows.TryGetValue(accountNo, out var row)) yield break;
        var stack = new Stack<BudgetRow>();
        stack.Push(row);
        var seen = new HashSet<string>();
        while (stack.Count > 0)
        {
            var r = stack.Pop();
            if (!seen.Add(r.AccountNo)) continue;
            var kids = Children(r.AccountNo);
            if (kids.Count == 0)
            {
                if (!r.IsGroup) yield return r;
            }
            else foreach (var k in kids) stack.Push(k);
        }
    }

    public Totals Of(string accountNo)
    {
        if (string.IsNullOrEmpty(accountNo)) return Totals.Zero;
        if (_totals.TryGetValue(accountNo, out var t)) return t;
        t = new Totals();
        foreach (var leaf in Leaves(accountNo)) t.Add(leaf);
        _totals[accountNo] = t;
        return t;
    }

    public Totals Of(IEnumerable<string> accounts) => Totals.Sum(accounts.Distinct().Select(Of));

    /// <summary>True when <paramref name="accountNo"/> lies inside the subtree of <paramref name="ancestor"/>.</summary>
    public bool IsUnder(string accountNo, string ancestor)
    {
        var cur = Find(accountNo);
        var guard = 0;
        while (cur is not null && guard++ < 50)
        {
            if (cur.AccountNo == ancestor) return true;
            cur = Find(cur.ParentAccountNo);
        }
        return false;
    }
}
