import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { ChartConfiguration } from 'chart.js';
import { BaseChartDirective } from 'ng2-charts';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { COLORS, formatDate, ils, mil, pct, tone, util } from '../../core/format';
import { Amount, BranchSummary } from '../../core/models';
import { legendBottom } from '../../shared/charts';
import { BarComponent, LoadingComponent, RingComponent } from '../../shared/ui';

type SortKey = 'size' | 'cov' | 'net' | 'name';

/** Symbolic income budget (₪) that marks a branch with reduced activity (e.g. closed for renovation). */
const SMALL_BUDGET = 300;

@Component({
  selector: 'app-branches',
  imports: [BaseChartDirective, BarComponent, RingComponent, LoadingComponent, RouterLink],
  templateUrl: './branches.html',
  styleUrl: './branches.scss',
})
export class BranchesComponent {
  private readonly api = inject(ApiService);
  protected readonly auth = inject(AuthService);

  protected readonly data = rxResource({
    params: () => this.api.dataVersion(),
    stream: () => this.api.branches(),
  });

  protected readonly d = computed(() => this.data.value() ?? null);
  protected readonly pace = computed(() => this.d()?.meta.pace ?? 0);
  protected readonly errorText = computed(() => (this.data.error() ? errorMessage(this.data.error()) : null));
  protected readonly sort = signal<SortKey>('size');
  protected readonly sorts: { key: SortKey; label: string }[] = [
    { key: 'size', label: 'לפי היקף' },
    { key: 'cov', label: 'לפי כיסוי הוצאות' },
    { key: 'net', label: 'לפי יתרה' },
    { key: 'name', label: 'לפי שם' },
  ];

  protected readonly mil = mil;
  protected readonly pct = pct;
  protected readonly ils = ils;
  protected readonly util = util;
  protected readonly date = formatDate;
  protected readonly Math = Math;

  protected readonly canOpenCard = computed(() => this.auth.hasScreen('branchCard'));

  protected readonly totals = computed(() => {
    const branches = this.d()?.branches ?? [];
    const sum = (f: (x: BranchSummary) => Amount) => branches.reduce((a, x) => ({ planned: a.planned + f(x).planned, actual: a.actual + f(x).actual }), { planned: 0, actual: 0 });
    const sumN = (f: (x: BranchSummary) => Amount | null) => (branches.some((x) => f(x) !== null) ? sum((x) => f(x) ?? { planned: 0, actual: 0 }) : null);
    const income = sum((x) => x.income);
    const expense = sum((x) => x.expense);
    const own = sum((x) => x.ownIncome);
    return { income, expense, own, rebates: sumN((x) => x.rebates), marketingCoop: sumN((x) => x.marketingCoop), coverage: expense.actual ? own.actual / expense.actual : 0 };
  });

  protected readonly sorted = computed(() => {
    const branches = [...(this.d()?.branches ?? [])];
    const cov = (f: BranchSummary) => (f.expense.actual ? f.ownIncome.actual / f.expense.actual : 0);
    const net = (f: BranchSummary) => f.income.actual - f.expense.actual;
    const cmp: Record<SortKey, (a: BranchSummary, b: BranchSummary) => number> = {
      size: (a, b) => b.expense.actual - a.expense.actual,
      cov: (a, b) => cov(b) - cov(a),
      net: (a, b) => net(b) - net(a),
      name: (a, b) => a.name.localeCompare(b.name, 'he'),
    };
    return branches.sort(cmp[this.sort()]);
  });

  protected coverage(f: BranchSummary): number {
    return f.expense.actual ? f.ownIncome.actual / f.expense.actual : 0;
  }

  protected badge(f: BranchSummary): { cls: string; text: string } | null {
    const pace = this.pace();
    if (util(f.expense) > pace + 0.1) return { cls: 'b-over', text: 'חריגה בהוצאות' };
    if (f.income.planned <= SMALL_BUDGET) return { cls: 'b-small', text: 'פעילות מצומצמת / בשיפוץ' };
    if (f.income.planned && util(f.income) >= pace) return { cls: 'b-ok', text: 'מכירות בקצב' };
    return null;
  }

  protected expenseOver(f: BranchSummary): boolean {
    return tone(util(f.expense), this.pace()) === 'over';
  }

  protected scrollToBranch(key: string): void {
    document.getElementById('branch-' + key)?.scrollIntoView({ behavior: 'smooth', block: 'center' });
  }

  protected readonly chart = computed<ChartConfiguration<'bar'> | null>(() => {
    const d = this.d();
    if (!d) return null;
    const branches = [...d.branches].sort((a, b) => b.expense.actual - a.expense.actual);
    const m = (v: number | null | undefined) => +((v ?? 0) / 1e6).toFixed(2);
    const pending = (k: 'rebates' | 'marketingCoop') => (branches.every((f) => f[k] === null) ? ' (טרם שויך)' : '');
    const ds = (label: string, stack: string, data: number[], color: string) => ({
      label, stack, data, backgroundColor: color, borderColor: color, borderRadius: 4, barPercentage: 0.85, categoryPercentage: 0.7,
    });
    return {
      type: 'bar',
      data: {
        labels: branches.map((f) => f.name),
        datasets: [
          ds('הכנסות ישירות', 'inc', branches.map((f) => m(f.ownIncome.actual)), COLORS.inc),
          ds('בונוסים מספקים' + pending('rebates'), 'inc', branches.map((f) => m(f.rebates?.actual)), COLORS.incLight),
          ds('השתתפות ספקים' + pending('marketingCoop'), 'inc', branches.map((f) => m(f.marketingCoop?.actual)), COLORS.incLighter),
          ds('הוצאות', 'exp', branches.map((f) => m(f.expense.actual)), COLORS.exp),
        ],
      },
      options: {
        indexAxis: 'y',
        onClick: (_e, els) => {
          if (els.length) this.scrollToBranch(branches[els[0].index].key);
        },
        plugins: {
          legend: legendBottom,
          tooltip: { rtl: true, callbacks: { label: (c) => `${c.dataset.label}: ${c.raw} מ׳ ₪` } },
        },
        scales: {
          x: { stacked: true, reverse: true, grid: { color: COLORS.grid }, ticks: { callback: (v) => `${v} מ׳` } },
          y: { stacked: true, position: 'right', grid: { display: false } },
        },
      },
    };
  });
}
