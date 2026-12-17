import { HttpClient, HttpContext, HttpContextToken, HttpParams } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

/** API base URL from the environment, without a trailing slash (e.g. http://localhost:5080/api or /api). */
export const API_URL = environment.apiUrl.replace(/\/+$/, '');
/** Origin that serves /api/files/... (empty when the API is on the same site as the Angular app). */
export const API_ORIGIN = /^https?:\/\//i.test(API_URL) ? new URL(API_URL).origin : '';

/** Marks a request whose 401 must not sign the user out (e.g. the login call itself). */
export const SKIP_AUTH_REDIRECT = new HttpContextToken<boolean>(() => false);
/** Marks a mutating request that should not trigger a data refresh in open screens. */
export const NO_REFRESH = new HttpContextToken<boolean>(() => false);

type ParamValue = string | number | boolean | null | undefined | Date | (string | number | boolean)[];

/** Builds query parameters: skips null / undefined / empty strings, repeats array values (types=Villa&types=Plot). */
export function toParams(query: object = {}): HttpParams {
  let params = new HttpParams();
  for (const [key, raw] of Object.entries(query) as [string, ParamValue][]) {
    if (raw === null || raw === undefined || raw === '') continue;
    if (Array.isArray(raw)) {
      for (const v of raw) if (v !== null && v !== undefined && v !== '') params = params.append(key, String(v));
    } else {
      params = params.set(key, raw instanceof Date ? raw.toISOString() : String(raw));
    }
  }
  return params;
}

/** Thin typed wrapper over HttpClient for the PropertyPro Web API. */
@Injectable({ providedIn: 'root' })
export class ApiClient {
  private readonly http = inject(HttpClient);

  get<T>(path: string, query?: object): Observable<T> {
    return this.http.get<T>(`${API_URL}${path}`, { params: toParams(query) });
  }
  post<T>(path: string, body: unknown = {}, context?: HttpContext): Observable<T> {
    return this.http.post<T>(`${API_URL}${path}`, body, { context });
  }
  put<T>(path: string, body: unknown = {}, context?: HttpContext): Observable<T> {
    return this.http.put<T>(`${API_URL}${path}`, body, { context });
  }
  patch<T>(path: string, body: unknown = {}, context?: HttpContext): Observable<T> {
    return this.http.patch<T>(`${API_URL}${path}`, body, { context });
  }
  delete<T>(path: string, query?: object): Observable<T> {
    return this.http.delete<T>(`${API_URL}${path}`, { params: toParams(query) });
  }
  /** multipart/form-data upload (the browser sets the boundary header). */
  upload<T>(path: string, form: FormData, context?: HttpContext): Observable<T> {
    return this.http.post<T>(`${API_URL}${path}`, form, { context });
  }
}

/**
 * Bumped after every successful create / update / delete call to the API.
 * Screens that show lists or details read `changes()` so they reload after a save made anywhere in the admin.
 */
@Injectable({ providedIn: 'root' })
export class DataChanges {
  private readonly _changes = signal(0);
  readonly changes = this._changes.asReadonly();
  bump(): void { this._changes.update(n => n + 1); }
}

/** Converts a data: URL (from the image picker / canvas resize) into a Blob for multipart upload. */
export function dataUrlToBlob(dataUrl: string): Blob {
  const [head, body = ''] = dataUrl.split(',', 2);
  const mime = /data:([^;]+)/.exec(head ?? '')?.[1] ?? 'application/octet-stream';
  const bin = atob(body);
  const bytes = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
  return new Blob([bytes], { type: mime });
}

/** File extension the server expects for an image MIME type. */
export function extensionFor(mime: string): string {
  return mime === 'image/png' ? '.png' : mime === 'image/webp' ? '.webp' : mime === 'application/pdf' ? '.pdf' : '.jpg';
}
