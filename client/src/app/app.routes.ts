import { Routes } from '@angular/router';
import { adminGuard, authGuard, branchGuard, guestGuard, homeRedirect, logsGuard, screenGuard } from './core/guards';
import { ShellComponent } from './layout/shell';
import { ForbiddenComponent } from './pages/forbidden';
import { LoginComponent } from './pages/login';

export const routes: Routes = [
  { path: 'login', component: LoginComponent, canActivate: [guestGuard], title: 'כניסה' },
  {
    path: '',
    component: ShellComponent,
    canActivate: [authGuard],
    children: [
      { path: '', pathMatch: 'full', canActivate: [homeRedirect], children: [] },
      {
        path: 'macro',
        canActivate: [screenGuard('macro')],
        loadComponent: () => import('./pages/macro/macro').then((m) => m.MacroComponent),
        title: 'מבט ניהולי מאקרו',
      },
      {
        path: 'branches',
        pathMatch: 'full',
        canActivate: [screenGuard('branches')],
        loadComponent: () => import('./pages/branches/branches').then((m) => m.BranchesComponent),
        title: 'תצוגת סניפים',
      },
      {
        path: 'branches/:key',
        canActivate: [screenGuard('branchCard'), branchGuard],
        loadComponent: () => import('./pages/branch-card/branch-card').then((m) => m.BranchCardComponent),
        title: 'כרטיס סניף',
      },
      {
        path: 'admin/users',
        canActivate: [adminGuard],
        loadComponent: () => import('./pages/admin/users').then((m) => m.UsersComponent),
        title: 'ניהול משתמשים',
      },
      {
        path: 'admin/logs',
        canActivate: [logsGuard],
        loadComponent: () => import('./pages/admin/logs').then((m) => m.LogsComponent),
        title: 'יומנים',
      },
      { path: 'forbidden', component: ForbiddenComponent, title: 'אין הרשאה' },
    ],
  },
  { path: '**', redirectTo: '' },
];
