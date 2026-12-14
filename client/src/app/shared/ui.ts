import { Component, computed, input } from '@angular/core';
import { pct, tone } from '../core/format';

/** Utilisation bar with the year's pace marker (fills from the right, RTL). */
@Component({
  selector: 'app-bar',
  template: `
    <div class="bar" [class.sm]="size() === 'sm'" [class.md]="size() === 'md'">
      <div class="fill" [style.width.%]="width()" [style.background]="color()"></div>
      @if (pace() !== null) {
        <div class="pace" [style.right.%]="pacePos()"></div>
      }
    </div>
  `,
  styles: [':host { display: block; flex: 1; min-width: 14px; }'],
})
export class BarComponent {
  readonly value = input.required<number>();
  readonly pace = input<number | null>(null);
  readonly baseColor = input('var(--exp)');
  /** When set, the bar turns red above pace+10 and grey 25 points below pace. */
  readonly toned = input(false);
  readonly size = input<'lg' | 'md' | 'sm'>('lg');

  protected readonly width = computed(() => Math.max(0, Math.min(this.value(), 1)) * 100);
  protected readonly pacePos = computed(() => Math.min(this.pace() ?? 0, 1) * 100);
  protected readonly color = computed(() => {
    if (!this.toned() || this.pace() === null) return this.baseColor();
    const t = tone(this.value(), this.pace()!);
    return t === 'over' ? 'var(--bad)' : t === 'under' ? '#b4b2a9' : this.baseColor();
  });
}

/** Small bar + percentage, as used in unit tables. */
@Component({
  selector: 'app-util-cell',
  imports: [BarComponent],
  template: `
    <div class="pc">
      <app-bar [value]="value()" [pace]="pace()" [toned]="true" [baseColor]="baseColor()" size="sm" />
      <span [class.red]="t() === 'over'" [class.grey]="t() === 'under'">{{ label() }}</span>
    </div>
  `,
})
export class UtilCellComponent {
  readonly value = input.required<number>();
  readonly pace = input.required<number>();
  readonly baseColor = input('var(--exp)');
  protected readonly t = computed(() => tone(this.value(), this.pace()));
  protected readonly label = computed(() => pct(this.value()));
}

/** Expense-coverage ring (percentage in the middle): green from 100%, amber from 90%, red below. */
@Component({
  selector: 'app-ring',
  template: `
    <svg viewBox="0 0 42 42" [attr.width]="size()" [attr.height]="size()">
      <circle cx="21" cy="21" r="17" fill="none" stroke="#eceae3" stroke-width="5" />
      <circle cx="21" cy="21" r="17" fill="none" [attr.stroke]="color()" stroke-width="5" stroke-linecap="round"
        [attr.stroke-dasharray]="dash()" transform="rotate(-90 21 21)" />
      <text x="21" y="25" text-anchor="middle" font-size="11" font-weight="600" fill="#444">{{ label() }}</text>
    </svg>
  `,
  styles: [':host { display: inline-flex; flex: none; }'],
})
export class RingComponent {
  readonly value = input.required<number>();
  readonly size = input(42);
  private readonly c = 2 * Math.PI * 17;
  protected readonly dash = computed(() => `${this.c * Math.max(0, Math.min(this.value(), 1))} ${this.c}`);
  protected readonly label = computed(() => pct(this.value()));
  protected readonly color = computed(() => (this.value() >= 1 ? '#1d9e75' : this.value() >= 0.9 ? '#ef9f27' : '#e24b4a'));
}

@Component({
  selector: 'app-loading',
  template: `<div class="state"><div class="spinner"></div>{{ text() }}</div>`,
})
export class LoadingComponent {
  readonly text = input('טוען נתונים…');
}
