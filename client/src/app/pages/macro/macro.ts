import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { ChartConfiguration } from 'chart.js';
import { BaseChartDirective } from 'ng2-charts';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import {
  COLORS, MONTHS, formatDate, formatDateTime, mil, milSigned, pct, tone, util,
} from '../../core/format';
import { Amount, MacroSegment } from '../../core/models';
import { legendBottom, pacePlugin } from '../../shared/charts';
import { BarComponent, LoadingComponent, UtilCellComponent } from '../../shared/ui';

@Component({
  selector: 'app-macro',
  imports: [BaseChartDirective, BarComponent, UtilCellComponent, LoadingComponent, RouterLink],
  templateUrl: './macro.html',
})
export class MacroComponent {
  private readonly api = inject(ApiService);
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly data = rxResource({
    params: () => this.api.dataVersion(),
    stream: () => this.api.macro(),
  });

  protected readonly d = computed(() => this.data.value() ?? null);
  protected readonly pace = computed(() => this.d()?.meta.pace ?? 0);
  protected readonly errorText = computed(() => (this.data.error() ? errorMessage(this.data.error()) : null));

  protected readonly mil = mil;
  protected readonly milSigned = milSigned;
  protected readonly pct = pct;
  protected readonly util = util;
  protected readonly date = formatDate;
  protected readonly dateTime = formatDateTime;

  protected readonly net = computed(() => {
    const d = this.d();
    if (!d) return null;
    const actual = d.income.actual - d.expense.actual;
    const planned = d.income.planned - d.expense.planned;
    return {
      actual,
      planned,
      actualExFixed: actual + d.fixedAssets.actual,
      plannedExFixed: planned + d.fixedAssets.planned,
    };
  });

  protected readonly expenseTone = computed(() => tone(util(this.d()?.expense), this.pace()));

  protected seg(key: MacroSegment['key']): MacroSegment | undefined {
    return this.d()?.segments.find((s) => s.key === key);
  }

  protected segNet(s: MacroSegment): number {
    return s.income.actual - s.expense.actual;
  }

  protected canOpenBranch(key: string): boolean {
    return this.auth.hasScreen('branchCard') && this.auth.canSeeBranch(key);
  }

  protected openBranch(key: string): void {
    if (this.canOpenBranch(key)) this.router.navigate(['/branches', key]);
  }

  protected isNull(a: Amount | null): boolean {
    return a === null;
  }

  // ---------- reconciliation ----------

  protected readonly recon = computed(() => {
    const d = this.d();
    if (!d) return null;
    // The server's segment totals always include every branch, even when the branch table is filtered.
    const exp = d.segments.reduce((a, s) => a + s.expense.actual, 0);
    const inc = d.segments.reduce((a, s) => a + s.income.actual, 0);
    const ok = Math.abs(exp - d.expense.actual) < 1 && Math.abs(inc - d.income.actual) < 1;
    return { exp, inc, net: inc - exp, ok };
  });

  // ---------- charts ----------

  protected readonly trendChart = computed<ChartConfiguration<'line'> | null>(() => {
    const d = this.d();
    if (!d) return null;
    const m = d.monthly;
    const months = d.meta.monthsWithData;
    const cum = (values: (number | null)[]) => {
      let sum = 0;
      return values.map((v, i) => {
        if (v === null || i >= months) return null;
        sum += v;
        return +(sum / 1e6).toFixed(2);
      });
    };
    const cumAll = (values: number[]) => {
      let sum = 0;
      return values.map((v) => +((sum += v) / 1e6).toFixed(2));
    };
    const incA = cum(m.incomeActual);
    const expA = cum(m.expenseActual);
    const forecast = (a: (number | null)[]) => {
      if (months <= 0 || months >= 12) return a.map(() => null);
      const last = a[months - 1] ?? 0;
      const perMonth = last / months;
      return a.map((_, i) => (i < months - 1 ? null : +(last + perMonth * (i - (months - 1))).toFixed(2)));
    };
    const line = (label: string, data: (number | null)[], color: string, extra: object = {}) => ({
      label, data, borderColor: color, backgroundColor: color, tension: 0, pointRadius: 2, borderWidth: 2, ...extra,
    });
    const hasForecast = months > 0 && months < 12;
    return {
      type: 'line',
      data: {
        labels: MONTHS,
        datasets: [
          line('הכנסות בפועל', incA, COLORS.inc),
          line('הוצאות בפועל', expA, COLORS.exp),
          line('תקציב הכנסות', cumAll(m.incomePlanned), COLORS.inc, { borderDash: [4, 4], pointRadius: 0, borderWidth: 1.5 }),
          line('תקציב הוצאות', cumAll(m.expensePlanned), COLORS.exp, { borderDash: [4, 4], pointRadius: 0, borderWidth: 1.5 }),
          ...(hasForecast
            ? [
                line('תחזית', forecast(expA), COLORS.expLight, { borderDash: [2, 3], pointRadius: 0 }),
                line('', forecast(incA), COLORS.incLighter, { borderDash: [2, 3], pointRadius: 0 }),
              ]
            : []),
        ],
      },
      options: {
        plugins: {
          legend: { ...legendBottom, labels: { boxWidth: 12, filter: (i) => i.text !== '' } },
          tooltip: { rtl: true, callbacks: { label: (c) => `${c.dataset.label || 'תחזית'}: ${c.raw} מ׳ ₪` } },
        },
        scales: {
          y: { beginAtZero: true, grid: { color: COLORS.grid }, ticks: { callback: (v) => `${v} מ׳` } },
          x: { grid: { display: false }, reverse: true },
        },
      },
    };
  });

  protected readonly donutChart = computed<ChartConfiguration<'doughnut'> | null>(() => {
    const d = this.d();
    if (!d) return null;
    const labels = d.segments.map((s) => (s.key === 'other' ? `${s.title} (כולל לא משויך)` : s.title));
    return {
      type: 'doughnut',
      data: {
        labels,
        datasets: [{
          data: d.segments.map((s) => +(s.expense.actual / 1e6).toFixed(2)),
          backgroundColor: [COLORS.exp, COLORS.note, COLORS.inc],
          borderWidth: 2,
          borderColor: '#fff',
        }],
      },
      options: {
        cutout: '62%',
        plugins: {
          legend: legendBottom,
          tooltip: { rtl: true, callbacks: { label: (c) => `${c.label}: ${c.raw} מ׳ ₪` } },
        },
      },
    };
  });

  protected readonly sourcesChart = computed<ChartConfiguration<'bar'> | null>(() => {
    const d = this.d();
    if (!d) return null;
    const src = d.incomeSources;
    const ds = (label: string, data: number[], color: string) => ({
      label, data, backgroundColor: color, borderRadius: 4, barPercentage: 0.9, categoryPercentage: 0.7,
    });
    return {
      type: 'bar',
      data: {
        labels: src.map((s) => s.name),
        datasets: [
          ds('תקציב', src.map((s) => +(s.amount.planned / 1e6).toFixed(2)), COLORS.budget),
          ds('בפועל', src.map((s) => +(s.amount.actual / 1e6).toFixed(2)), COLORS.inc),
        ],
      },
      options: {
        plugins: {
          legend: legendBottom,
          tooltip: { rtl: true, callbacks: { label: (c) => `${c.dataset.label}: ${c.raw} מ׳ ₪` } },
        },
        scales: { x: { reverse: true, grid: { display: false } }, y: { grid: { color: COLORS.grid } } },
      },
    };
  });

  protected readonly segPlugins = [pacePlugin(() => Math.round(this.pace() * 100))];

  protected readonly segsChart = computed<ChartConfiguration<'bar'> | null>(() => {
    const d = this.d();
    if (!d) return null;
    const pace = this.pace();
    const values = d.segments.map((s) => Math.round(util(s.expense) * 100));
    return {
      type: 'bar',
      data: {
        labels: d.segments.map((s) => s.title),
        datasets: [{
          data: values,
          backgroundColor: values.map((v) => {
            const t = tone(v / 100, pace);
            return t === 'over' ? COLORS.bad : t === 'under' ? COLORS.grey : COLORS.exp;
          }),
          borderRadius: 4,
          barThickness: 16,
        }],
      },
      options: {
        indexAxis: 'y',
        layout: { padding: { top: 14 } },
        plugins: { legend: { display: false }, tooltip: { callbacks: { label: (c) => `${c.raw}%` } } },
        scales: {
          x: { min: 0, max: Math.max(110, ...values.map((v) => v + 5)), reverse: true, ticks: { callback: (v) => `${v}%` }, grid: { color: COLORS.grid } },
          y: { position: 'right', grid: { display: false } },
        },
      },
    };
  });

  protected scrollTo(id: string): void {
    document.getElementById(id)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  protected onDonutClick(e: { active?: object[] }): void {
    const el = e.active?.[0] as { index?: number } | undefined;
    const seg = el?.index !== undefined ? this.d()?.segments[el.index] : undefined;
    if (seg) this.scrollTo('seg-' + seg.key);
  }
}
