import { AfterViewInit, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { errorMessage } from '../core/api.service';
import { AuthService } from '../core/auth.service';

@Component({
  selector: 'app-login',
  imports: [FormsModule],
  template: `
    <div class="wrap">
      <div class="box">
        <h1>דשבורדים · רשת לדוגמה</h1>
        <p class="sub">כניסה עם חשבון הארגון. הגישה למערכת ניתנת על ידי מנהל המשתמשים בלבד.</p>

        @if (expired) { <div class="alert-box info">פג תוקף ההתחברות, יש להתחבר מחדש</div> }
        @if (error()) { <div class="alert-box error">{{ error() }}</div> }

        @if (cfg()?.googleClientId) {
          <div class="provider" #google></div>
        }
        @if (cfg()?.microsoftClientId) {
          <button class="ms" (click)="microsoft()" [disabled]="busy()">
            <svg width="18" height="18" viewBox="0 0 21 21" aria-hidden="true">
              <rect x="1" y="1" width="9" height="9" fill="#f25022" /><rect x="11" y="1" width="9" height="9" fill="#7fba00" />
              <rect x="1" y="11" width="9" height="9" fill="#00a4ef" /><rect x="11" y="11" width="9" height="9" fill="#ffb900" />
            </svg>
            כניסה עם Microsoft
          </button>
        }
        @if (!cfg()?.googleClientId && !cfg()?.microsoftClientId && !cfg()?.devLogin) {
          <div class="alert-box error">לא הוגדר אף ספק התחברות בשרת (Google / Microsoft).</div>
        }

        @if (cfg()?.devLogin) {
          <form class="dev" (ngSubmit)="dev()">
            <div class="sep"><span>כניסת פיתוח</span></div>
            <input class="input" type="email" name="email" [(ngModel)]="devEmail" placeholder="דוא״ל משתמש קיים" required dir="ltr" />
            <button class="btn" type="submit" [disabled]="busy() || !devEmail">כניסה</button>
            <span class="sub">זמין רק כשהשרת מוגדר EnableDevLogin</span>
          </form>
        }
      </div>
    </div>
  `,
  styles: [`
    .wrap { min-height: 100vh; display: flex; align-items: center; justify-content: center; padding: 24px; }
    .box { background: #fff; border: 1px solid var(--line); border-radius: 16px; padding: 32px; width: 380px; max-width: 100%;
      display: flex; flex-direction: column; gap: 14px; align-items: stretch; }
    h1 { margin: 0; font-size: 22px; font-weight: 600; }
    .provider { display: flex; justify-content: center; min-height: 44px; }
    .ms { display: flex; align-items: center; justify-content: center; gap: 10px; border: 1px solid #dadce0; background: #fff;
      border-radius: 4px; height: 40px; cursor: pointer; font-size: 14px; color: #3c4043; width: 280px; align-self: center; }
    .ms:hover { background: #f8f9fa; }
    .dev { display: flex; flex-direction: column; gap: 8px; }
    .sep { display: flex; align-items: center; gap: 8px; color: var(--muted); font-size: 12px; }
    .sep::before, .sep::after { content: ''; flex: 1; border-top: 1px solid var(--line); }
  `],
})
export class LoginComponent implements AfterViewInit {
  private readonly auth = inject(AuthService);
  protected readonly cfg = this.auth.config;
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly expired = inject(ActivatedRoute).snapshot.queryParamMap.has('expired');
  protected devEmail = '';
  private readonly google = viewChild<ElementRef<HTMLElement>>('google');

  ngAfterViewInit(): void {
    const el = this.google()?.nativeElement;
    if (el) {
      this.auth.renderGoogleButton(el, (msg) => this.error.set(msg)).catch((e: Error) => this.error.set(e.message));
    }
  }

  protected async microsoft(): Promise<void> {
    await this.run(() => this.auth.loginMicrosoft());
  }

  protected async dev(): Promise<void> {
    await this.run(() => this.auth.loginDev(this.devEmail.trim()));
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
    } catch (e) {
      const err = e as { errorCode?: string; message?: string };
      // MSAL errors (popup closed etc.) carry errorCode; server errors carry ProblemDetails.
      if (err?.errorCode === 'user_cancelled') return;
      this.error.set(err?.errorCode ? `שגיאת התחברות Microsoft: ${err.message}` : errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
