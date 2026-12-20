import { HttpContext } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, map, tap } from 'rxjs';
import { CurrentUser, RoleName } from '../models/models';
import { safeStorage } from '../utils/storage';
import { ApiClient, NO_REFRESH, SKIP_AUTH_REDIRECT } from './api.service';

const SESSION_KEY = 'pp.auth';

export type Permission =
  | 'dashboard' | 'properties.view' | 'properties.edit' | 'properties.delete' | 'properties.verify'
  | 'leads' | 'leads.assign' | 'leads.delete' | 'customers' | 'customers.delete' | 'visits' | 'followups'
  | 'agents.view' | 'agents.manage' | 'reports' | 'settings';

/**
 * Which screens and buttons each role sees. This only shapes the UI — every permission is enforced again
 * by the API's authorization policies, so editing this in the browser grants nothing.
 */
const ROLE_PERMISSIONS: Record<RoleName, Permission[]> = {
  Admin: ['dashboard', 'properties.view', 'properties.edit', 'properties.delete', 'properties.verify', 'leads', 'leads.assign', 'leads.delete',
    'customers', 'customers.delete', 'visits', 'followups', 'agents.view', 'agents.manage', 'reports', 'settings'],
  Agent: ['dashboard', 'properties.view', 'properties.edit', 'leads', 'customers', 'visits', 'followups', 'settings'],
  Sales: ['dashboard', 'properties.view', 'leads', 'leads.assign', 'customers', 'visits', 'followups', 'agents.view', 'reports', 'settings'],
  Customer: []
};

interface LoginResponse { token: string; expiresAt: string; user: CurrentUser; }
interface Session { token: string; expiresAt: string; user: CurrentUser; }

/**
 * Signs in against the PropertyPro API (POST /api/auth/login). The API verifies the password hash and returns a
 * short-lived JWT; the browser keeps only that token and the public profile (never the password).
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(ApiClient);
  private readonly router = inject(Router);

  private readonly session = signal<Session | null>(this.restore());
  readonly user = computed(() => this.session()?.user ?? null);
  readonly isLoggedIn = computed(() => !!this.session());
  readonly role = computed(() => this.user()?.role ?? null);
  readonly isStaff = computed(() => { const r = this.role(); return !!r && r !== 'Customer'; });

  constructor() {
    // Refresh the profile (role, name, agent link) from the server; a revoked or expired token signs the user out.
    // Deferred so the HTTP interceptor (which reads this service) is not resolved while the service is still being constructed.
    if (this.session()) queueMicrotask(() => this.api.get<CurrentUser>('/auth/me').subscribe({ next: u => this.patchUser(u), error: () => undefined }));
  }

  /** JWT for the API interceptor; null when signed out or expired. */
  token(): string | null {
    const s = this.session();
    if (!s) return null;
    if (new Date(s.expiresAt).getTime() <= Date.now()) { this.clear(); return null; }
    return s.token;
  }

  login(email: string, password: string): Observable<CurrentUser> {
    return this.api.post<LoginResponse>('/auth/login', { email: email.trim(), password }, this.quiet())
      .pipe(map(r => this.start(r)));
  }

  /** Creates a website (Customer) account — staff accounts are created by an administrator. */
  register(dto: { fullName: string; email: string; phone: string; password: string }): Observable<CurrentUser> {
    return this.api.post<LoginResponse>('/auth/register', {
      fullName: dto.fullName.trim(), email: dto.email.trim(), phone: dto.phone?.trim() || null, password: dto.password
    }, this.quiet()).pipe(map(r => this.start(r)));
  }

  /** Changes the password. The API signs out every other session and returns a fresh token for this browser. */
  changePassword(current: string, next: string): Observable<CurrentUser> {
    return this.api.post<LoginResponse>('/auth/change-password', { currentPassword: current, newPassword: next }, this.quiet())
      .pipe(map(r => this.start(r)));
  }

  /** Emails a reset link if the account exists (the response is the same either way). */
  forgotPassword(email: string): Observable<{ message: string }> {
    return this.api.post<{ message: string }>('/auth/forgot-password', { email: email.trim() }, this.quiet());
  }

  resetPassword(token: string, newPassword: string): Observable<void> {
    return this.api.post<void>('/auth/reset-password', { token, newPassword }, this.quiet());
  }

  updateProfile(dto: { fullName: string; phone: string | null }): Observable<CurrentUser> {
    return this.api.put<CurrentUser>('/auth/profile', { fullName: dto.fullName.trim(), phone: dto.phone?.trim() || null })
      .pipe(tap(u => this.patchUser(u)));
  }

  /** Signs out here and on the server: the token stops working everywhere, not just in this browser. */
  logout(redirect = true): void {
    if (this.session()) this.api.post<void>('/auth/logout', {}, this.quiet()).subscribe({ error: () => undefined });
    this.clear();
    if (redirect) this.router.navigate(['/login']);
  }

  /** Called by the HTTP interceptor when the API rejects the token. */
  sessionExpired(): void {
    if (!this.session()) return;
    // During the first navigation router.url is still "/", so fall back to the address bar.
    const returnUrl = this.router.url !== '/' ? this.router.url : (typeof location !== 'undefined' ? location.pathname + location.search : '/');
    this.clear();
    this.router.navigate(['/login'], { queryParams: { returnUrl, expired: 1 } });
  }

  can(permission: Permission): boolean {
    const role = this.role();
    return !!role && (ROLE_PERMISSIONS[role] ?? []).includes(permission);
  }

  hasRole(...roles: RoleName[]): boolean {
    const role = this.role();
    return !!role && roles.includes(role);
  }

  /** Agent id of the signed-in agent (the API scopes their lists to "my" records). */
  scopeAgentId(): number | null {
    const u = this.user();
    return u?.role === 'Agent' ? u.agentId : null;
  }

  private quiet(): HttpContext {
    return new HttpContext().set(SKIP_AUTH_REDIRECT, true).set(NO_REFRESH, true);
  }

  private start(r: LoginResponse): CurrentUser {
    const s: Session = { token: r.token, expiresAt: r.expiresAt, user: normalise(r.user) };
    safeStorage.setJson(SESSION_KEY, s);
    this.session.set(s);
    return s.user;
  }

  private patchUser(u: CurrentUser): void {
    const s = this.session();
    if (!s) return;
    const next = { ...s, user: normalise(u) };
    safeStorage.setJson(SESSION_KEY, next);
    this.session.set(next);
  }

  private clear(): void {
    safeStorage.remove(SESSION_KEY);
    safeStorage.remove('pp.session'); // demo-era session key
    this.session.set(null);
  }

  private restore(): Session | null {
    const s = safeStorage.getJson<Session | null>(SESSION_KEY, null);
    if (!s?.token || !s.user || new Date(s.expiresAt).getTime() <= Date.now()) return null;
    return { ...s, user: normalise(s.user) };
  }
}

function normalise(u: CurrentUser): CurrentUser {
  return { id: u.id, fullName: u.fullName, email: u.email, role: u.role, agentId: u.agentId ?? null, phone: u.phone ?? null };
}
