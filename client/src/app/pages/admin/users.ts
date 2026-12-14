import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { ROLE_LABELS, formatDateTime } from '../../core/format';
import { Role, Screen, UserDto, UserInput, UserOptions } from '../../core/models';
import { LoadingComponent } from '../../shared/ui';

interface Draft extends UserInput { id: string | null; }

const ROLE_HELP: Record<Role, string> = {
  GeneralManager: 'גישה מלאה לכל הדשבורדים, לכל הנתונים ולניהול המשתמשים.',
  FinanceOfficer: 'גישה לדשבורדים שנבחרו. ללא בחירת סניפים = כל הסניפים.',
  BranchManager: 'גישה לנתוני הסניפים שנבחרו בלבד, בתצוגת הסניפים ובכרטיס הסניף.',
  UserManager: 'גישה למסכי ניהול המשתמשים בלבד, ללא נתוני תקציב.',
};

@Component({
  selector: 'app-users',
  imports: [FormsModule, LoadingComponent],
  templateUrl: './users.html',
  styleUrl: './users.scss',
})
export class UsersComponent {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);

  protected readonly users = signal<UserDto[] | null>(null);
  protected readonly options = signal<UserOptions | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly draft = signal<Draft | null>(null);
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly filter = signal('');

  protected readonly roleLabels = ROLE_LABELS;
  protected readonly roleHelp = ROLE_HELP;
  protected readonly dateTime = formatDateTime;
  protected readonly meId = computed(() => this.auth.user()?.id);

  protected readonly roleOptions = computed(() => {
    const o = this.options();
    if (!o) return [];
    const d = this.draft();
    // Only a general manager may grant the general-manager role.
    return o.roles.filter((r) => r.key !== 'GeneralManager' || o.canManageGeneralManagers || d?.role === 'GeneralManager');
  });

  protected readonly screenOptions = computed(() => {
    const o = this.options();
    const d = this.draft();
    if (!o || !d) return [];
    if (d.role === 'FinanceOfficer') return o.screens;
    if (d.role === 'BranchManager') return o.screens.filter((s) => o.branchManagerScreens.includes(s.key as Screen));
    return [];
  });

  protected readonly visibleUsers = computed(() => {
    const q = this.filter().trim().toLowerCase();
    const list = this.users() ?? [];
    return q ? list.filter((u) => u.email.includes(q) || (u.displayName ?? '').toLowerCase().includes(q)) : list;
  });

  constructor() {
    this.load();
  }

  protected load(): void {
    this.loadError.set(null);
    forkJoin([this.api.users(), this.api.userOptions()]).subscribe({
      next: ([users, options]) => {
        this.users.set(users);
        this.options.set(options);
      },
      error: (e) => this.loadError.set(errorMessage(e)),
    });
  }

  protected branchName(key: string): string {
    return this.options()?.branches.find((f) => f.key === key)?.label ?? key;
  }

  protected screenLabel(key: string): string {
    return this.options()?.screens.find((s) => s.key === key)?.label ?? key;
  }

  protected accessSummary(u: UserDto): string {
    switch (u.role) {
      case 'GeneralManager': return 'הכל';
      case 'UserManager': return 'ניהול משתמשים';
      default: {
        const screens = u.allowedScreens.map((s) => this.screenLabel(s)).join(', ') || 'אין מסכים';
        const branches = u.branchKeys.length ? u.branchKeys.map((f) => this.branchName(f)).join(', ') : u.role === 'FinanceOfficer' ? 'כל הסניפים' : 'אין סניפים';
        return `${screens} · ${branches}`;
      }
    }
  }

  protected canEdit(u: UserDto): boolean {
    return u.role !== 'GeneralManager' || !!this.options()?.canManageGeneralManagers;
  }

  protected add(): void {
    const o = this.options();
    this.formError.set(null);
    this.draft.set({
      id: null, email: '', displayName: '', role: 'FinanceOfficer', isActive: true,
      allowedScreens: (o?.screens.map((s) => s.key) ?? []) as Screen[], branchKeys: [],
    });
  }

  protected edit(u: UserDto): void {
    this.formError.set(null);
    this.draft.set({
      id: u.id, email: u.email, displayName: u.displayName ?? '', role: u.role, isActive: u.isActive,
      allowedScreens: [...u.allowedScreens], branchKeys: [...u.branchKeys],
    });
  }

  protected cancel(): void {
    this.draft.set(null);
  }

  protected patch(p: Partial<Draft>): void {
    this.draft.update((d) => (d ? { ...d, ...p } : d));
  }

  protected setRole(role: Role): void {
    const o = this.options();
    const d = this.draft();
    if (!d || !o) return;
    let screens = d.allowedScreens;
    if (role === 'BranchManager') {
      screens = screens.filter((s) => o.branchManagerScreens.includes(s));
      if (!screens.length) screens = [...o.branchManagerScreens];
    } else if (role === 'FinanceOfficer' && !screens.length) {
      screens = o.screens.map((s) => s.key) as Screen[];
    }
    this.patch({ role, allowedScreens: screens });
  }

  protected toggleScreen(key: string, on: boolean): void {
    const d = this.draft();
    if (!d) return;
    const set = new Set(d.allowedScreens);
    if (on) set.add(key as Screen); else set.delete(key as Screen);
    this.patch({ allowedScreens: [...set] });
  }

  protected toggleBranch(key: string, on: boolean): void {
    const d = this.draft();
    if (!d) return;
    const set = new Set(d.branchKeys);
    if (on) set.add(key); else set.delete(key);
    this.patch({ branchKeys: [...set] });
  }

  protected save(): void {
    const d = this.draft();
    if (!d) return;
    if (!d.email.trim()) { this.formError.set('יש להזין כתובת דוא״ל'); return; }
    if (d.role === 'BranchManager' && !d.branchKeys.length) { this.formError.set('יש לבחור לפחות סניף אחד למנהל סניף'); return; }

    const input: UserInput = {
      email: d.email.trim(),
      displayName: d.displayName?.trim() || null,
      role: d.role,
      isActive: d.isActive,
      allowedScreens: d.allowedScreens,
      branchKeys: d.role === 'FinanceOfficer' || d.role === 'BranchManager' ? d.branchKeys : [],
    };
    this.saving.set(true);
    this.formError.set(null);
    const request = d.id ? this.api.updateUser(d.id, input) : this.api.createUser(input);
    request.subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.draft.set(null);
        this.users.update((list) => {
          const rest = (list ?? []).filter((u) => u.id !== saved.id);
          return [...rest, saved].sort((a, b) => a.email.localeCompare(b.email));
        });
      },
      error: (e) => {
        this.saving.set(false);
        this.formError.set(errorMessage(e));
      },
    });
  }

  protected remove(u: UserDto): void {
    if (!confirm(`למחוק את המשתמש ${u.email}? הפעולה אינה הפיכה.`)) return;
    this.api.deleteUser(u.id).subscribe({
      next: () => {
        this.users.update((list) => (list ?? []).filter((x) => x.id !== u.id));
        if (this.draft()?.id === u.id) this.draft.set(null);
      },
      error: (e) => alert(errorMessage(e)),
    });
  }
}
