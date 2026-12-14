import { Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { ChartConfiguration } from 'chart.js';
import { BaseChartDirective } from 'ng2-charts';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { COLORS, MONTHS, formatDate, ils, mil, pct, util } from '../../core/format';
import { Amount, BranchCard, GroupAmount, ItemAmount } from '../../core/models';
import { legendBottom } from '../../shared/charts';
import { BarComponent, LoadingComponent } from '../../shared/ui';

/** Symbolic income budget (₪) that marks a branch with reduced activity (e.g. closed for renovation). */
const SMALL_BUDGET = 300;
const ACTIVITY_COLORS: Record<string, string> = {
  'כלי בית ומטבח': '#1d9e75',
  'טקסטיל ומצעים': '#378add',
  'ריהוט': '#7f77dd',
  'תאורה ועיצוב': '#ef9f27',
  'השכרת שטחים': '#639922',
  'משלוחים, הרכבה ושירות': '#5dcaa5',
  'הכנסות אחרות': '#b4b2a9',
  'אחר': '#d3d1c7',
};

type AlertKind = 'r' | 'a' | 'g';

@Component({
  selector: 'app-branch-card',
  imports: [BaseChartDirective, BarComponent, LoadingComponent, RouterLink],
  templateUrl: './branch-card.html',
  styleUrl: './branch-card.scss',
})
export class BranchCardComponent {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthService);

  /** Route parameter (component input binding). */
  readonly key = input.required<string>();

  protected readonly data = rxResource({
    params: () => ({ v: this.api.dataVersion(), key: this.key() }),
    stream: ({ params }) => this.api.branchCard(params.key),
  });

  protected readonly d = computed(() => this.data.value() ?? null);
  protected readonly pace = computed(() => this.d()?.meta.pace ?? 0);
  protected readonly errorText = computed(() => (this.data.error() ? errorMessage(this.data.error()) : null));
  protected readonly open = signal<Set<string> | null>(null);

  protected readonly mil = mil;
  protected readonly pct = pct;
  protected readonly ils = ils;
  protected readonly util = util;
  protected readonly date = formatDate;

  protected color(name: string): string {
    return ACTIVITY_COLORS[name] ?? '#ccc';
  }

  protected go(key: string): void {
    this.open.set(null);
    this.router.navigate(['/branches', key]);
  }

  protected readonly summary = computed(() => {
    const d = this.d();
    if (!d) return null;
    const f = d.branch;
    const net = f.income.actual - f.expense.actual;
    const coverage = f.expense.actual ? f.ownIncome.actual / f.expense.actual : 0;
    const smallBudget = f.income.planned <= SMALL_BUDGET;
    return { f, net, netPlanned: f.income.planned - f.expense.planned, coverage, smallBudget, open: f.reserved + f.openRequirements };
  });

  // ---------- accordion ----------

  protected isOpen(name: string, index: number): boolean {
    const set = this.open();
    return set === null ? index === 0 : set.has(name);
  }

  protected toggle(name: string, index: number): void {
    const set = new Set(this.open() ?? (this.d()?.expenseCategories[0] ? [this.d()!.expenseCategories[0].name] : []));
    if (this.isOpen(name, index)) set.delete(name);
    else set.add(name);
    this.open.set(set);
  }

  /** Accounts with neither a budget nor an actual are hidden. */
  protected visibleItems(g: GroupAmount): ItemAmount[] {
    return g.items.filter((i) => i.amount.planned || i.amount.actual);
  }

  protected itemUtil(a: Amount): number | null {
    return a.planned ? a.actual / a.planned : null;
  }

  protected itemClass(a: Amount): string {
    const u = this.itemUtil(a);
    if (u === null) return a.actual ? 'red' : 'grey';
    if (u > this.pace() + 0.15) return 'red';
    if (u < this.pace() - 0.25) return 'grey';
    return '';
  }

  protected groupOver(g: GroupAmount): boolean {
    return util(g.amount) > this.pace() + 0.1;
  }

  // ---------- alerts ----------

  protected readonly alerts = computed<{ kind: AlertKind; text: string }[]>(() => {
    const d = this.d();
    const s = this.summary();
    if (!d || !s) return [];
    const pace = this.pace();
    const out: { kind: AlertKind; text: string }[] = [];

    for (const g of d.expenseCategories) {
      for (const i of g.items) {
        if (i.amount.planned && i.amount.actual / i.amount.planned > pace + 0.15) {
          out.push({ kind: 'r', text: `${i.name}: ניצול ${pct(i.amount.actual / i.amount.planned)} מהתקציב, מעל קצב השנה` });
        } else if (!i.amount.planned && i.amount.actual > 0) {
          out.push({ kind: 'r', text: `${i.name}: ביצוע של ${ils(i.amount.actual)} ₪ ללא תקציב` });
        }
      }
    }
    for (const g of d.expenseCategories) {
      if (g.amount.planned && util(g.amount) < pace - 0.25) {
        out.push({ kind: 'a', text: `${g.name}: ניצול ${pct(util(g.amount))} בלבד. תת-ביצוע או תקציב שאפשר להעביר` });
      }
    }
    const incU = util(s.f.income);
    if (!s.smallBudget && incU < pace - 0.1) out.push({ kind: 'a', text: `הכנסות הסניף ב-${pct(incU)} מהתקציב, מתחת לקצב השנה` });
    if (s.smallBudget) out.push({ kind: 'a', text: `תקציב ההכנסות סמלי (${ils(s.f.income.planned)} ₪). הסניף סגור או בשיפוץ` });
    if (!s.smallBudget && incU >= pace) out.push({ kind: 'g', text: `מכירות בקצב: ${pct(incU)} מהתקציב` });
    if (s.open > 20000) out.push({ kind: 'a', text: `הזמנות רכש ודרישות פתוחות בסך ${ils(s.open)} ₪ עדיין לא נרשמו כביצוע` });

    return out.length ? out.slice(0, 8) : [{ kind: 'g', text: 'אין חריגות' }];
  });

  // ---------- charts ----------

  protected readonly activitiesChart = computed<ChartConfiguration<'doughnut'> | null>(() => {
    const d = this.d();
    if (!d || !d.branch.ownIncome.actual) return null;
    const acts = d.activities.filter((a) => a.amount.actual > 0);
    return {
      type: 'doughnut',
      data: {
        labels: acts.map((a) => a.name),
        datasets: [{ data: acts.map((a) => a.amount.actual), backgroundColor: acts.map((a) => this.color(a.name)), borderWidth: 2, borderColor: '#fff' }],
      },
      options: {
        cutout: '60%',
        plugins: { legend: { display: false }, tooltip: { rtl: true, callbacks: { label: (c) => `${c.label}: ${mil(c.raw as number, 2)} מ׳ ₪` } } },
      },
    };
  });

  protected readonly categoriesChart = computed<ChartConfiguration<'bar'> | null>(() => {
    const d = this.d();
    if (!d) return null;
    const cats = d.expenseCategories.filter((c) => c.amount.planned || c.amount.actual);
    const pace = this.pace();
    const m = (v: number) => +(v / 1e6).toFixed(3);
    return {
      type: 'bar',
      data: {
        labels: cats.map((c) => c.name),
        datasets: [
          { label: 'תקציב', data: cats.map((c) => m(c.amount.planned)), backgroundColor: COLORS.budget, borderRadius: 4, barPercentage: 0.9, categoryPercentage: 0.75 },
          {
            label: 'בפועל',
            data: cats.map((c) => m(c.amount.actual)),
            backgroundColor: cats.map((c) => (c.amount.planned && util(c.amount) > pace + 0.1 ? COLORS.bad : COLORS.exp)),
            borderRadius: 4, barPercentage: 0.9, categoryPercentage: 0.75,
          },
        ],
      },
      options: {
        indexAxis: 'y',
        plugins: { legend: legendBottom, tooltip: { rtl: true, callbacks: { label: (c) => `${c.dataset.label}: ${c.raw} מ׳ ₪` } } },
        scales: {
          x: { reverse: true, grid: { color: COLORS.grid }, ticks: { callback: (v) => `${v} מ׳` } },
          y: { position: 'right', grid: { display: false } },
        },
      },
    };
  });

  protected readonly monthlyChart = computed<ChartConfiguration<'bar'> | null>(() => {
    const d = this.d();
    if (!d) return null;
    const n = Math.max(1, d.meta.monthsWithData);
    const k = (v: number | null) => (v === null ? null : Math.round(v / 1000));
    return {
      type: 'bar',
      data: {
        labels: MONTHS.slice(0, n),
        datasets: [
          { label: 'הכנסות', data: d.monthly.incomeActual.slice(0, n).map(k), backgroundColor: COLORS.inc, borderRadius: 3 },
          { label: 'הוצאות', data: d.monthly.expenseActual.slice(0, n).map(k), backgroundColor: COLORS.exp, borderRadius: 3 },
        ],
      },
      options: {
        plugins: { legend: legendBottom, tooltip: { rtl: true, callbacks: { label: (c) => `${c.dataset.label}: ${c.raw} אלף ₪` } } },
        scales: { x: { reverse: true, grid: { display: false } }, y: { grid: { color: COLORS.grid }, ticks: { callback: (v) => `${v}K` } } },
      },
    };
  });

  protected codes(g: GroupAmount): string {
    return g.items.map((i) => i.code).join(', ');
  }

  protected activityNames(d: BranchCard): string {
    return d.activities.map((a) => a.name).join(' · ');
  }

  protected categoriesHeight(d: BranchCard): number {
    return Math.max(230, d.expenseCategories.length * 34);
  }
}
