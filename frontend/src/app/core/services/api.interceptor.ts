import { HttpErrorResponse, HttpEvent, HttpInterceptorFn, HttpRequest, HttpResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, map, tap, throwError } from 'rxjs';
import { API_ORIGIN, API_URL, DataChanges, NO_REFRESH, SKIP_AUTH_REDIRECT } from './api.service';
import { AuthService } from './auth.service';

const FILES_PATH = '/api/files/';

/**
 * For calls to the PropertyPro API only (never map tiles or image CDNs):
 * - adds the signed-in user's JWT;
 * - rewrites relative /api/files/... URLs in responses to the API origin (and back in request bodies),
 *   so uploaded photos display when the API runs on a different port in development;
 * - signs the user out when the API answers 401 (expired or revoked token);
 * - bumps DataChanges after successful create / update / delete calls so open screens refresh.
 */
export const apiInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.startsWith(API_URL)) return next(req);
  const auth = inject(AuthService);
  const changes = inject(DataChanges);

  const token = auth.token();
  let request: HttpRequest<unknown> = req;
  if (token) request = request.clone({ setHeaders: { Authorization: `Bearer ${token}` } });
  if (API_ORIGIN && request.body && !(request.body instanceof FormData)) request = request.clone({ body: rewrite(request.body, toRelative) });
  const mutating = req.method !== 'GET' && req.method !== 'HEAD';

  return next(request).pipe(
    map((event: HttpEvent<unknown>) => (API_ORIGIN && event instanceof HttpResponse && event.body ? event.clone({ body: rewrite(event.body, toAbsolute) }) : event)),
    tap(event => { if (mutating && event instanceof HttpResponse && !req.context.get(NO_REFRESH)) changes.bump(); }),
    catchError((err: unknown) => {
      if (err instanceof HttpErrorResponse && err.status === 401 && token && !req.context.get(SKIP_AUTH_REDIRECT)) auth.sessionExpired();
      return throwError(() => err);
    })
  );
};

const toAbsolute = (s: string) => (s.startsWith(FILES_PATH) ? API_ORIGIN + s : s);
const toRelative = (s: string) => (s.startsWith(API_ORIGIN + FILES_PATH) ? s.slice(API_ORIGIN.length) : s);

function rewrite(value: unknown, fn: (s: string) => string): unknown {
  if (typeof value === 'string') return fn(value);
  if (Array.isArray(value)) return value.map(v => rewrite(v, fn));
  if (value && typeof value === 'object' && Object.getPrototypeOf(value) === Object.prototype) {
    const out: Record<string, unknown> = {};
    for (const [k, v] of Object.entries(value)) out[k] = rewrite(v, fn);
    return out;
  }
  return value;
}
