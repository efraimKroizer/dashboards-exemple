import { HttpErrorResponse } from '@angular/common/http';
import { ErrorHandler, Injectable } from '@angular/core';

const TOKEN_KEY = 'storechain.token';
const MAX_REPORTS_PER_PAGE = 20;
const DUPLICATE_WINDOW_MS = 30_000;

/**
 * Sends unhandled browser errors to the server's error log (in addition to the console).
 * HTTP errors are not sent: the server already logs its own failures.
 */
@Injectable()
export class GlobalErrorHandler implements ErrorHandler {
  private sent = 0;
  private readonly recent = new Map<string, number>();

  handleError(error: unknown): void {
    console.error(error);
    try {
      this.report(error);
    } catch {
      // Reporting must never throw from the error handler.
    }
  }

  private report(error: unknown): void {
    const err = unwrap(error);
    if (err instanceof HttpErrorResponse) return;

    const message = err instanceof Error ? `${err.name}: ${err.message}` : String(err);
    const now = Date.now();
    const last = this.recent.get(message);
    if (last && now - last < DUPLICATE_WINDOW_MS) return;
    if (this.sent >= MAX_REPORTS_PER_PAGE) return;
    this.recent.set(message, now);
    this.sent++;

    const headers: Record<string, string> = { 'Content-Type': 'application/json' };
    const token = localStorage.getItem(TOKEN_KEY);
    if (token) headers['Authorization'] = `Bearer ${token}`;

    // fetch rather than HttpClient: no interceptors, no dependency cycles, and keepalive survives a page unload.
    fetch('/api/logs/client', {
      method: 'POST',
      headers,
      keepalive: true,
      body: JSON.stringify({
        kind: error instanceof PromiseRejectionEvent ? 'unhandledrejection' : 'error',
        message: message.slice(0, 2000),
        stack: err instanceof Error ? (err.stack ?? '').slice(0, 15000) : null,
        url: location.href.slice(0, 1000),
      }),
    }).catch(() => undefined);
  }
}

/** Angular wraps some errors (e.g. rejections, zone-less callbacks); report the original one. */
function unwrap(error: unknown): unknown {
  if (error instanceof PromiseRejectionEvent) return error.reason;
  const withRejection = error as { rejection?: unknown };
  if (withRejection && typeof withRejection === 'object' && 'rejection' in withRejection) return withRejection.rejection;
  return error;
}
