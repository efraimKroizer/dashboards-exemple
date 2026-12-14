import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import {
  AccessLogItem, DataMeta, ErrorLogDetail, ErrorLogItem, BranchCard, BranchesDashboard, LogSummary, MacroDashboard, Paged,
  UserDto, UserInput, UserOptions,
} from './models';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  /** Bumped after a cache refresh so open dashboards reload. */
  readonly dataVersion = signal(0);
  /** Latest data date info, shown in the header. */
  readonly meta = signal<DataMeta | null>(null);

  getMeta(): Observable<DataMeta> {
    return this.http.get<DataMeta>('/api/budget/meta').pipe(tap((m) => this.meta.set(m)));
  }

  refresh(): Observable<DataMeta> {
    return this.http.post<DataMeta>('/api/budget/refresh', {}).pipe(
      tap((m) => {
        this.meta.set(m);
        this.dataVersion.update((v) => v + 1);
      }),
    );
  }

  macro(): Observable<MacroDashboard> {
    return this.http.get<MacroDashboard>('/api/dashboard/macro').pipe(tap((d) => this.meta.set(d.meta)));
  }

  branches(): Observable<BranchesDashboard> {
    return this.http.get<BranchesDashboard>('/api/dashboard/branches').pipe(tap((d) => this.meta.set(d.meta)));
  }

  branchCard(key: string): Observable<BranchCard> {
    return this.http
      .get<BranchCard>(`/api/dashboard/branches/${encodeURIComponent(key)}`)
      .pipe(tap((d) => this.meta.set(d.meta)));
  }

  users(): Observable<UserDto[]> {
    return this.http.get<UserDto[]>('/api/users');
  }

  userOptions(): Observable<UserOptions> {
    return this.http.get<UserOptions>('/api/users/options');
  }

  createUser(input: UserInput): Observable<UserDto> {
    return this.http.post<UserDto>('/api/users', input);
  }

  updateUser(id: string, input: UserInput): Observable<UserDto> {
    return this.http.put<UserDto>(`/api/users/${id}`, input);
  }

  deleteUser(id: string): Observable<void> {
    return this.http.delete<void>(`/api/users/${id}`);
  }

  logSummary(): Observable<LogSummary> {
    return this.http.get<LogSummary>('/api/logs/summary');
  }

  errorLogs(filter: Record<string, string | number | null | undefined>): Observable<Paged<ErrorLogItem>> {
    return this.http.get<Paged<ErrorLogItem>>('/api/logs/errors', { params: toParams(filter) });
  }

  errorLog(id: number): Observable<ErrorLogDetail> {
    return this.http.get<ErrorLogDetail>(`/api/logs/errors/${id}`);
  }

  accessLogs(filter: Record<string, string | number | null | undefined>): Observable<Paged<AccessLogItem>> {
    return this.http.get<Paged<AccessLogItem>>('/api/logs/access', { params: toParams(filter) });
  }

  /** Tells the server that the client blocked navigation to a screen the user may not open (access log). */
  reportRouteDenied(path: string, reason: string): void {
    this.http.post('/api/logs/route-denied', { path, reason }).subscribe({ error: () => undefined });
  }
}

function toParams(filter: Record<string, string | number | null | undefined>): HttpParams {
  let p = new HttpParams();
  for (const [k, v] of Object.entries(filter)) {
    if (v !== null && v !== undefined && v !== '') p = p.set(k, String(v));
  }
  return p;
}

/**
 * Reads the server's ProblemDetails title, falling back to a generic message.
 * Server errors carry a trace code that matches the entry in the error log.
 */
export function errorMessage(err: unknown): string {
  const e = err as { status?: number; error?: { title?: string; detail?: string; traceId?: string } };
  let text: string;
  if (e?.error?.title) text = e.error.detail ? `${e.error.title}. ${e.error.detail}` : e.error.title;
  else if (e?.status === 0) text = 'אין חיבור לשרת';
  else if (e?.status === 403) text = 'אין הרשאה';
  else if (e?.status === 429) text = 'יותר מדי בקשות, נסו שוב בעוד דקה';
  else text = 'אירעה שגיאה';
  if ((e?.status ?? 0) >= 500 && e?.error?.traceId) text += ` (קוד מעקב: ${e.error.traceId})`;
  return text;
}
