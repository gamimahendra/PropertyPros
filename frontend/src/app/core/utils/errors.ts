import { HttpErrorResponse } from '@angular/common/http';

/** Error raised in the browser before a request is sent (client-side validation, missing input…). */
export class DemoError extends Error {
  constructor(message: string, readonly kind: 'validation' | 'notFound' | 'forbidden' | 'conflict' | 'storage' = 'validation',
              readonly fields: Record<string, string> = {}) {
    super(message);
    this.name = 'DemoError';
  }
}

/** RFC 7807 problem details returned by the PropertyPro API. */
interface Problem { title?: string; detail?: string; status?: number; errors?: Record<string, string[] | string>; }

const problemOf = (err: HttpErrorResponse): Problem | null => (err.error && typeof err.error === 'object' ? (err.error as Problem) : null);

/** "CustomerPhone" / "$.customerPhone" / "Lead.Status" → "customerPhone" / "status" (form control names). */
function controlName(key: string): string {
  const last = key.replace(/^\$\.?/, '').split('.').pop() ?? key;
  const clean = last.replace(/\[\d+\]$/, '');
  return clean ? clean[0]!.toLowerCase() + clean.slice(1) : key;
}

/** User-friendly message for any error thrown by a service or returned by the API. */
export function problemMessage(err: unknown): string | null {
  if (err instanceof DemoError) return err.message;
  if (err instanceof HttpErrorResponse) {
    if (err.status === 0) return 'Cannot reach the PropertyPro server. Check that the API is running and try again.';
    const p = problemOf(err);
    const first = p?.errors ? Object.values(p.errors).flat()[0] : null;
    if (err.status === 400) return (p?.detail && p.detail !== 'Please correct the highlighted fields.' && p.detail !== 'One or more validation errors occurred.' ? p.detail : first) ?? p?.detail ?? 'Please check the highlighted fields.';
    if (err.status === 401) return 'Please sign in to continue.';
    if (err.status === 403) return p?.detail && p.detail !== 'Forbidden' ? p.detail : 'You do not have permission to perform this action.';
    if (err.status === 404) return p?.detail ?? 'The record was not found. It may have been removed.';
    if (err.status === 413) return 'The file is too large.';
    if (err.status === 429) return 'Too many attempts. Please wait a minute and try again.';
    if (err.status >= 500) return 'Something went wrong on the server. Please try again.';
    return p?.detail ?? p?.title ?? err.statusText ?? null;
  }
  if (err instanceof Error && err.message) return err.message;
  return null;
}

/** Field-level validation errors keyed by form control name. */
export function fieldErrors(err: unknown): Record<string, string> {
  if (err instanceof DemoError) return err.fields;
  if (err instanceof HttpErrorResponse && err.status === 400) {
    const errors = problemOf(err)?.errors ?? {};
    const out: Record<string, string> = {};
    for (const [k, v] of Object.entries(errors)) {
      const msg = Array.isArray(v) ? v[0] : v;
      if (msg) out[controlName(k)] ??= msg;
    }
    return out;
  }
  return {};
}

export function isNotFound(err: unknown): boolean {
  return (err instanceof DemoError && err.kind === 'notFound') || (err instanceof HttpErrorResponse && err.status === 404);
}
