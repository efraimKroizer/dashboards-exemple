export type Role = 'GeneralManager' | 'BranchManager' | 'FinanceOfficer' | 'UserManager';
export type Screen = 'macro' | 'branches' | 'branchCard';

export interface BranchRef { key: string; name: string; }

export interface Me {
  id: string;
  email: string;
  name: string | null;
  role: Role;
  screens: Screen[];
  /** null = every branch */
  branches: string[] | null;
  canAdmin: boolean;
  canRefresh: boolean;
  canViewErrorLogs: boolean;
  canViewAccessLogs: boolean;
  branchOptions: BranchRef[];
}

export interface AuthConfig {
  googleClientId: string | null;
  microsoftClientId: string | null;
  microsoftTenant: string;
  devLogin: boolean;
}

export interface LoginResponse { token: string; expiresAt: string; user: Me; }

export interface Amount { planned: number; actual: number; }

export interface DataMeta {
  fetchedAt: string;
  source: string;
  year: number;
  dataDate: string;
  /** share of the year that passed, 0–1 */
  pace: number;
  monthsWithData: number;
}

export interface MonthlySeries {
  incomePlanned: number[];
  incomeActual: (number | null)[];
  expensePlanned: number[];
  expenseActual: (number | null)[];
}

export interface NamedAmount { name: string; amount: Amount; }

export interface SegmentUnit {
  key: string;
  name: string;
  expense: Amount;
  ownIncome: Amount;
  rebates: Amount | null;
  marketingCoop: Amount | null;
  income: Amount;
}

export interface UnassignedRow { name: string; expense: Amount; income: Amount; }

export interface MacroSegment {
  key: 'branches' | 'kiosks' | 'other';
  title: string;
  expense: Amount;
  income: Amount;
  ownIncome: Amount;
  rebates: Amount | null;
  marketingCoop: Amount | null;
  units: SegmentUnit[];
  unassigned: UnassignedRow[];
}

export interface MacroDashboard {
  meta: DataMeta;
  income: Amount;
  expense: Amount;
  fixedAssets: Amount;
  monthly: MonthlySeries;
  incomeSources: NamedAmount[];
  segments: MacroSegment[];
  branchesFiltered: boolean;
}

export interface BranchSummary {
  key: string;
  name: string;
  expenseAccount: string;
  incomeAccount: string;
  expense: Amount;
  ownIncome: Amount;
  rebates: Amount | null;
  marketingCoop: Amount | null;
  income: Amount;
  reserved: number;
  openRequirements: number;
}

export interface BranchesDashboard { meta: DataMeta; branches: BranchSummary[]; }

export interface ItemAmount { code: string; name: string; amount: Amount; }
export interface GroupAmount { name: string; amount: Amount; items: ItemAmount[]; }

export interface BranchCard {
  meta: DataMeta;
  branch: BranchSummary;
  activities: GroupAmount[];
  expenseCategories: GroupAmount[];
  monthly: MonthlySeries;
  accessibleBranches: BranchRef[];
}

export interface UserDto {
  id: string;
  email: string;
  displayName: string | null;
  role: Role;
  isActive: boolean;
  allowedScreens: Screen[];
  branchKeys: string[];
  createdAt: string;
  lastLoginAt: string | null;
}

export interface UserInput {
  email: string;
  displayName: string | null;
  role: Role;
  isActive: boolean;
  allowedScreens: Screen[];
  branchKeys: string[];
}

export interface Option { key: string; label: string; }

export interface Paged<T> { items: T[]; total: number; page: number; pageSize: number; }

export interface ErrorLogItem {
  id: number;
  timestamp: string;
  level: string;
  source: 'server' | 'client';
  category: string;
  message: string;
  path: string | null;
  method: string | null;
  userEmail: string | null;
  traceId: string | null;
  hasDetails: boolean;
}

export interface ErrorLogDetail extends Omit<ErrorLogItem, 'hasDetails'> {
  details: string | null;
  userId: string | null;
  ip: string | null;
  userAgent: string | null;
}

export interface AccessLogItem {
  id: number;
  timestamp: string;
  event: string;
  statusCode: number;
  userEmail: string | null;
  role: string | null;
  path: string | null;
  method: string | null;
  detail: string | null;
  ip: string | null;
  userAgent: string | null;
}

export interface LogSummary {
  errorsLast24h: number;
  accessLast24h: number;
  accessByEvent7d: { event: string; count: number }[];
}

export interface UserOptions {
  roles: Option[];
  screens: Option[];
  branchManagerScreens: Screen[];
  branches: Option[];
  canManageGeneralManagers: boolean;
}
