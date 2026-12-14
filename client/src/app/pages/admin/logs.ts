import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { ROLE_LABELS } from '../../core/format';
import { ErrorLogDetail } from '../../core/models';
import { LoadingComponent } from '../../shared/ui';

type Tab = 'errors' | 'access';

export const ACCESS_EVENT_LABELS: Record<string, string> = {
  MissingToken: 'גישה ללא התחברות',
  InvalidToken: 'אסימון התחברות לא תקין',
  ExpiredToken: 'פג תוקף התחברות',
  InactiveUser: 'משתמש מושבת או שנמחק',
  Forbidden: 'גישה ללא הרשאה',
  BranchForbidden: 'סניף שאינו בהרשאה',
  AdminRuleViolation: 'פעולת ניהול אסורה',
  LoginRefused: 'כניסה נדחתה (משתמש לא רשום)',
  LoginFailed: 'כניסה נכשלה (אימות מול הספק)',
  ClientRouteDenied: 'ניווט חסום במסך',
};

/** Events that usually mean someone tried something they may not do (shown in red). */
const SERIOUS = new Set(['Forbidden', 'BranchForbidden', 'AdminRuleViolation', 'LoginRefused', 'InvalidToken', 'ClientRouteDenied', 'InactiveUser']);

const PAGE_SIZE = 50;

function isoDayStart(d: string): string | null {
  return d ? new Date(d + 'T00:00:00').toISOString() : null;
}

function isoDayEnd(d: string): string | null {
  if (!d) return null;
  const x = new Date(d + 'T00:00:00');
  x.setDate(x.getDate() + 1);
  return x.toISOString();
}

@Component({
  selector: 'app-logs',
  imports: [FormsModule, LoadingComponent],
  templateUrl: './logs.html',
  styleUrl: './logs.scss',
})
export class LogsComponent {
  private readonly api = inject(ApiService);
  protected readonly user = inject(AuthService).user;

  protected readonly tab = signal<Tab>(this.user()?.canViewErrorLogs ? 'errors' : 'access');
  protected readonly eventLabels = ACCESS_EVENT_LABELS;
  protected readonly eventKeys = Object.keys(ACCESS_EVENT_LABELS);
  protected readonly roleLabels = ROLE_LABELS;

  // Filters (edited in the form, applied with "search")
  protected from = '';
  protected to = '';
  protected text = '';
  protected level = '';
  protected source = '';
  protected event = '';
  private readonly applied = signal(0);
  protected readonly page = signal(1);

  protected readonly summary = rxResource({ stream: () => this.api.logSummary() });

  protected readonly errors = rxResource({
    params: () => (this.tab() === 'errors' ? { v: this.applied(), page: this.page() } : undefined),
    stream: ({ params }) =>
      this.api.errorLogs({
        from: isoDayStart(this.from), to: isoDayEnd(this.to), level: this.level, source: this.source, q: this.text.trim(),
        page: params.page, pageSize: PAGE_SIZE,
      }),
  });

  protected readonly access = rxResource({
    params: () => (this.tab() === 'access' ? { v: this.applied(), page: this.page() } : undefined),
    stream: ({ params }) =>
      this.api.accessLogs({
        from: isoDayStart(this.from), to: isoDayEnd(this.to), event: this.event, q: this.text.trim(),
        page: params.page, pageSize: PAGE_SIZE,
      }),
  });

  protected readonly current = computed(() => (this.tab() === 'errors' ? this.errors : this.access));
  protected readonly loadError = computed(() => {
    const e = this.current().error();
    return e ? errorMessage(e) : null;
  });
  protected readonly pages = computed(() => {
    const v = this.current().value();
    return v ? Math.max(1, Math.ceil(v.total / v.pageSize)) : 1;
  });

  // Error details (stack trace), loaded when a row is opened
  protected readonly openId = signal<number | null>(null);
  protected readonly detail = signal<ErrorLogDetail | null>(null);
  protected readonly detailError = signal<string | null>(null);
  protected readonly openAccessId = signal<number | null>(null);

  protected setTab(t: Tab): void {
    if (this.tab() === t) return;
    this.tab.set(t);
    this.page.set(1);
    this.openId.set(null);
    this.openAccessId.set(null);
  }

  protected search(): void {
    this.page.set(1);
    this.applied.update((v) => v + 1);
  }

  protected clear(): void {
    this.from = this.to = this.text = this.level = this.source = this.event = '';
    this.search();
  }

  /** Shows one kind of access event, e.g. from the summary chips. */
  protected showEvent(evt: string): void {
    this.event = evt;
    this.setTab('access');
    this.search();
  }

  protected go(page: number): void {
    this.page.set(Math.min(Math.max(1, page), this.pages()));
  }

  protected toggleError(id: number): void {
    if (this.openId() === id) {
      this.openId.set(null);
      return;
    }
    this.openId.set(id);
    this.detail.set(null);
    this.detailError.set(null);
    this.api.errorLog(id).subscribe({
      next: (d) => this.openId() === id && this.detail.set(d),
      error: (e) => this.detailError.set(errorMessage(e)),
    });
  }

  protected toggleAccess(id: number): void {
    this.openAccessId.set(this.openAccessId() === id ? null : id);
  }

  protected serious(evt: string): boolean {
    return SERIOUS.has(evt);
  }

  protected time(iso: string): string {
    return new Date(iso).toLocaleString('he-IL', {
      day: '2-digit', month: '2-digit', year: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit',
    });
  }

  protected copy(text: string | null | undefined): void {
    if (text) navigator.clipboard?.writeText(text).catch(() => undefined);
  }
}
