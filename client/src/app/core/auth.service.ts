import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { PublicClientApplication } from '@azure/msal-browser';
import { firstValueFrom } from 'rxjs';
import { errorMessage } from './api.service';
import { AuthConfig, LoginResponse, Me, Screen } from './models';

const TOKEN_KEY = 'storechain.token';

declare global {
  interface Window {
    google?: {
      accounts: {
        id: {
          initialize(options: { client_id: string; callback: (r: { credential: string }) => void; ux_mode?: string }): void;
          renderButton(el: HTMLElement, options: Record<string, unknown>): void;
          disableAutoSelect(): void;
        };
      };
    };
  }
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private msal: PublicClientApplication | null = null;

  readonly config = signal<AuthConfig | null>(null);
  readonly user = signal<Me | null>(null);
  readonly isLoggedIn = computed(() => this.user() !== null);

  get token(): string | null {
    return localStorage.getItem(TOKEN_KEY);
  }

  /** Runs once at start-up: reads the sign-in options and restores the session if a token is stored. */
  async init(): Promise<void> {
    try {
      this.config.set(await firstValueFrom(this.http.get<AuthConfig>('/api/auth/config')));
    } catch {
      this.config.set({ googleClientId: null, microsoftClientId: null, microsoftTenant: 'common', devLogin: false });
    }
    if (this.token) {
      try {
        this.user.set(await firstValueFrom(this.http.get<Me>('/api/auth/me')));
      } catch {
        this.clear();
      }
    }
  }

  hasScreen(screen: Screen): boolean {
    return this.user()?.screens.includes(screen) ?? false;
  }

  canSeeBranch(key: string): boolean {
    const u = this.user();
    if (!u) return false;
    return u.branchOptions.some((f) => f.key === key);
  }

  /** First page the user may open. */
  homeUrl(): string {
    const u = this.user();
    if (!u) return '/login';
    if (u.screens.includes('macro')) return '/macro';
    if (u.screens.includes('branches')) return '/branches';
    if (u.screens.includes('branchCard') && u.branchOptions.length) return `/branches/${u.branchOptions[0].key}`;
    if (u.canAdmin) return '/admin/users';
    return '/forbidden';
  }

  // ---- Google ----

  async renderGoogleButton(el: HTMLElement, onError: (msg: string) => void): Promise<void> {
    const clientId = this.config()?.googleClientId;
    if (!clientId) return;
    await loadScript('https://accounts.google.com/gsi/client');
    window.google!.accounts.id.initialize({
      client_id: clientId,
      callback: (r) => this.complete(this.http.post<LoginResponse>('/api/auth/google', { credential: r.credential })).catch((e) => onError(errorMessage(e))),
    });
    window.google!.accounts.id.renderButton(el, { theme: 'outline', size: 'large', text: 'signin_with', locale: 'he', width: 280 });
  }

  // ---- Microsoft ----

  async loginMicrosoft(): Promise<void> {
    const cfg = this.config();
    if (!cfg?.microsoftClientId) return;
    if (!this.msal) {
      this.msal = new PublicClientApplication({
        auth: {
          clientId: cfg.microsoftClientId,
          authority: `https://login.microsoftonline.com/${cfg.microsoftTenant || 'common'}`,
          redirectUri: window.location.origin + '/auth/redirect',
        },
        cache: { cacheLocation: 'sessionStorage' },
      });
      await this.msal.initialize();
    }
    const result = await this.msal.loginPopup({ scopes: ['openid', 'profile', 'email'], prompt: 'select_account' });
    await this.complete(this.http.post<LoginResponse>('/api/auth/microsoft', { idToken: result.idToken }));
  }

  // ---- Development ----

  async loginDev(email: string): Promise<void> {
    await this.complete(this.http.post<LoginResponse>('/api/auth/dev', { email }));
  }

  logout(): void {
    this.clear();
    window.google?.accounts.id.disableAutoSelect();
    this.router.navigateByUrl('/login');
  }

  /** Called by the interceptor when the server rejects the token. */
  sessionExpired(): void {
    if (!this.token && !this.user()) return;
    this.clear();
    this.router.navigate(['/login'], { queryParams: { expired: 1 } });
  }

  private async complete(request: ReturnType<HttpClient['post']>): Promise<void> {
    const res = (await firstValueFrom(request)) as LoginResponse;
    localStorage.setItem(TOKEN_KEY, res.token);
    this.user.set(res.user);
    const returnUrl = this.router.parseUrl(this.router.url).queryParams['returnUrl'];
    await this.router.navigateByUrl(typeof returnUrl === 'string' && returnUrl.startsWith('/') ? returnUrl : this.homeUrl());
  }

  private clear(): void {
    localStorage.removeItem(TOKEN_KEY);
    this.user.set(null);
  }
}

function loadScript(src: string): Promise<void> {
  return new Promise((resolve, reject) => {
    if (document.querySelector(`script[src="${src}"]`)) {
      const wait = () => (window.google ? resolve() : setTimeout(wait, 50));
      wait();
      return;
    }
    const s = document.createElement('script');
    s.src = src;
    s.async = true;
    s.onload = () => resolve();
    s.onerror = () => reject(new Error('טעינת ספריית ההתחברות נכשלה'));
    document.head.appendChild(s);
  });
}
