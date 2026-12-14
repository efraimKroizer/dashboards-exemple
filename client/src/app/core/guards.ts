import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { ApiService } from './api.service';
import { AuthService } from './auth.service';
import { Screen } from './models';

/** Signed-in users only; others go to the login page and come back afterwards. */
export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  return auth.isLoggedIn() ? true : router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/** The login page is only for signed-out users. */
export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isLoggedIn() ? inject(Router).parseUrl(auth.homeUrl()) : true;
};

/** Sends the user to the "no access" page and records the attempt in the server's access log. */
function deny(path: string, reason: string) {
  inject(ApiService).reportRouteDenied(path, reason);
  return inject(Router).parseUrl('/forbidden');
}

const SCREEN_LABELS: Record<Screen, string> = { macro: 'מבט ניהולי מאקרו', branches: 'תצוגת סניפים', branchCard: 'כרטיס סניף' };

/** Requires permission for a dashboard screen. */
export function screenGuard(screen: Screen): CanActivateFn {
  return (_route, state) =>
    inject(AuthService).hasScreen(screen) ? true : deny(state.url, `ניסיון לפתוח מסך ללא הרשאה: ${SCREEN_LABELS[screen]}`);
}

/** Branch card: the branch in the URL must be one the user may see. */
export const branchGuard: CanActivateFn = (route, state) => {
  const key = route.paramMap.get('key') ?? '';
  return inject(AuthService).canSeeBranch(key) ? true : deny(state.url, `ניסיון לפתוח כרטיס של סניף שאינו בהרשאה: ${key}`);
};

export const adminGuard: CanActivateFn = (_route, state) =>
  inject(AuthService).user()?.canAdmin ? true : deny(state.url, 'ניסיון לפתוח את ניהול המשתמשים ללא הרשאה');

export const logsGuard: CanActivateFn = (_route, state) => {
  const u = inject(AuthService).user();
  return u?.canViewErrorLogs || u?.canViewAccessLogs ? true : deny(state.url, 'ניסיון לפתוח את היומנים ללא הרשאה');
};

/** Sends "/" to the first screen the user may open. */
export const homeRedirect: CanActivateFn = () => {
  const auth = inject(AuthService);
  return inject(Router).parseUrl(auth.homeUrl());
};
