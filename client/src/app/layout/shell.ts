import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { ApiService, errorMessage } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import { formatDate, formatDateTime, ROLE_LABELS } from '../core/format';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <header class="hdr">
      <div class="hdr-in">
        <a class="brand" routerLink="/">רשת לדוגמה · דשבורדים</a>
        <nav>
          @if (auth.hasScreen('macro')) { <a routerLink="/macro" routerLinkActive="on">מבט מאקרו</a> }
          @if (auth.hasScreen('branches')) {
            <a routerLink="/branches" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: true }">תצוגת סניפים</a>
          }
          @if (auth.hasScreen('branchCard') && firstBranch()) {
            <a [routerLink]="['/branches', firstBranch()]" [class.on]="onBranchCard()">כרטיס סניף</a>
          }
          @if (user()?.canAdmin) { <a routerLink="/admin/users" routerLinkActive="on">ניהול משתמשים</a> }
          @if (user()?.canViewErrorLogs || user()?.canViewAccessLogs) { <a routerLink="/admin/logs" routerLinkActive="on">יומנים</a> }
        </nav>
        <div class="side">
          @if (api.meta(); as m) {
            <span class="meta" [title]="'עודכן: ' + dt(m.fetchedAt)">נתונים מ-{{ d(m.dataDate) }}</span>
          }
          @if (user()?.canRefresh) {
            <button class="btn sm" (click)="refresh()" [disabled]="refreshing()" title="משיכת הנתונים מחדש ממערכת ה-ERP">
              {{ refreshing() ? 'מרענן…' : '↻ רענון נתונים' }}
            </button>
          }
          <span class="who">
            <b>{{ user()?.name || user()?.email }}</b>
            <span class="sub">{{ roleLabel() }}</span>
          </span>
          <button class="btn sm" (click)="auth.logout()">יציאה</button>
        </div>
      </div>
      @if (message(); as msg) {
        <div class="toast" [class.err]="msg.error" (click)="message.set(null)">{{ msg.text }}</div>
      }
    </header>
    <router-outlet />
  `,
  styles: [`
    .hdr { background: #fff; border-bottom: 1px solid var(--line); position: sticky; top: 0; z-index: 10; }
    .hdr-in { max-width: 1320px; margin: 0 auto; padding: 8px 24px; display: flex; align-items: center; gap: 20px; flex-wrap: wrap; }
    .brand { font-weight: 700; color: var(--fg); text-decoration: none; font-size: 16px; }
    nav { display: flex; gap: 4px; flex-wrap: wrap; flex: 1; }
    nav a { text-decoration: none; color: var(--muted); padding: 5px 12px; border-radius: 999px; font-size: 14px; }
    nav a:hover { background: #f4f3ee; }
    nav a.on { background: var(--fg); color: #fff; }
    .side { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
    .meta { font-size: 12px; color: var(--muted); }
    .who { display: flex; flex-direction: column; line-height: 1.2; font-size: 13px; }
    .toast { max-width: 1320px; margin: 0 auto 8px; padding: 6px 24px; font-size: 13px; color: #085041; cursor: pointer; }
    .toast.err { color: #791f1f; }
  `],
})
export class ShellComponent {
  protected readonly auth = inject(AuthService);
  protected readonly api = inject(ApiService);
  protected readonly user = this.auth.user;
  protected readonly refreshing = signal(false);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);
  protected readonly firstBranch = computed(() => this.user()?.branchOptions[0]?.key ?? null);
  protected readonly roleLabel = computed(() => ROLE_LABELS[this.user()?.role ?? ''] ?? '');
  protected readonly d = formatDate;
  protected readonly dt = formatDateTime;

  constructor() {
    if (this.user()?.screens.length) this.api.getMeta().subscribe({ error: () => undefined });
  }

  private readonly router = inject(Router);
  private readonly url = toSignal(
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd), map(() => this.router.url)),
    { initialValue: this.router.url },
  );
  protected readonly onBranchCard = computed(() => /^\/branches\/[^/?]+/.test(this.url()));

  protected refresh(): void {
    this.refreshing.set(true);
    this.message.set(null);
    this.api.refresh().subscribe({
      next: (m) => {
        this.refreshing.set(false);
        this.message.set({ text: `הנתונים רועננו (${formatDateTime(m.fetchedAt)})`, error: false });
        setTimeout(() => this.message.set(null), 4000);
      },
      error: (e) => {
        this.refreshing.set(false);
        this.message.set({ text: errorMessage(e), error: true });
      },
    });
  }
}
