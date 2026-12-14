import { Amount } from './models';

const MINUS = '−';

function signed(text: string, v: number): string {
  return v < 0 ? MINUS + text : text;
}

/** Millions with a fixed number of digits, e.g. 24.9 */
export function mil(v: number | null | undefined, digits = 1): string {
  if (v === null || v === undefined) return '—';
  const abs = Math.abs(v) / 1e6;
  return signed(abs.toLocaleString('he-IL', { minimumFractionDigits: digits, maximumFractionDigits: digits }), v);
}

/** Millions with an explicit plus sign for positives. */
export function milSigned(v: number, digits = 1): string {
  return v > 0 ? '+' + mil(v, digits) : mil(v, digits);
}

/** Whole shekels, e.g. 1,234 */
export function ils(v: number | null | undefined): string {
  if (v === null || v === undefined) return '—';
  return signed(Math.round(Math.abs(v)).toLocaleString('he-IL'), Math.round(v));
}

export function pct(v: number | null | undefined): string {
  if (v === null || v === undefined || !isFinite(v)) return '—';
  return Math.round(v * 100) + '%';
}

/** Utilisation actual / planned (0 when nothing is planned). */
export function util(a: Amount | null | undefined): number {
  if (!a || !a.planned) return 0;
  return a.actual / a.planned;
}

export type UtilTone = 'over' | 'under' | 'ok';

/** Red when more than 10 points above the year's pace, grey when 25+ points below it. */
export function tone(u: number, pace: number, overBy = 0.1, underBy = 0.25): UtilTone {
  if (u > pace + overBy) return 'over';
  if (u < pace - underBy) return 'under';
  return 'ok';
}

export const COLORS = {
  inc: '#1d9e75',
  incLight: '#5dcaa5',
  incLighter: '#9fe1cb',
  exp: '#378add',
  expLight: '#9fc3ec',
  bad: '#e24b4a',
  note: '#7f77dd',
  grey: '#b4b2a9',
  budget: '#e3e1da',
  amber: '#ef9f27',
  muted: '#77756e',
  grid: '#eeece6',
};

export const MONTHS = ['ינו', 'פבר', 'מרץ', 'אפר', 'מאי', 'יונ', 'יול', 'אוג', 'ספט', 'אוק', 'נוב', 'דצמ'];

export function formatDate(iso: string): string {
  const [y, m, d] = iso.slice(0, 10).split('-');
  return `${d}/${m}/${y}`;
}

export function formatDateTime(iso: string): string {
  const dt = new Date(iso);
  return dt.toLocaleString('he-IL', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
}

export const ROLE_LABELS: Record<string, string> = {
  GeneralManager: 'מנהל כללי',
  FinanceOfficer: 'כלכלן',
  BranchManager: 'מנהל סניף',
  UserManager: 'מנהל משתמשים',
};
