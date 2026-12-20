import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, catchError, firstValueFrom, map, of, tap, timeout } from 'rxjs';
import { COMPANY } from '../config/company';
import { AREA_UNITS, AreaUnit, DISPLAY, PriceStyle } from '../utils/format';
import { safeStorage } from '../utils/storage';
import { ApiClient } from './api.service';

export interface CompanySettings { name: string; legalName: string; tagline: string; phone: string; whatsapp: string; email: string; address: string; hours: string; rera: string; }
export interface AppSettings {
  company: CompanySettings;
  /** Uploaded logo as a resized PNG / JPEG / WebP data URL, or null for the built-in logo. */
  logoDataUrl: string | null;
  priceStyle: PriceStyle;
  areaUnit: AreaUnit;
}

/** Last settings received from the API — used for the first paint and when the API is unreachable. Not a source of truth. */
const CACHE_KEY = 'pp.settings.cache';
const DEFAULT_COMPANY: CompanySettings = {
  name: COMPANY.name, legalName: COMPANY.legalName, tagline: COMPANY.tagline, phone: COMPANY.phone, whatsapp: COMPANY.whatsapp,
  email: COMPANY.email, address: COMPANY.address, hours: COMPANY.hours, rera: COMPANY.rera
};
export const DEFAULT_SETTINGS: AppSettings = { company: DEFAULT_COMPANY, logoDataUrl: null, priceStyle: 'lakh', areaUnit: 'sqft' };
export const DEFAULT_LOGO = 'assets/img/logo-mark.svg';

/**
 * Business settings (company details, logo, price / area display) stored in SQL Server (AppSettings table) through
 * GET/PUT/DELETE /api/settings. Anyone can read them; only administrators can change them (enforced by the API).
 */
@Injectable({ providedIn: 'root' })
export class SettingsService {
  private readonly api = inject(ApiClient);
  private readonly state = signal<AppSettings>(clean(safeStorage.getJson<Partial<AppSettings> | null>(CACHE_KEY, null)));
  readonly settings = this.state.asReadonly();
  readonly company = computed(() => this.state().company);
  readonly logo = computed(() => this.state().logoDataUrl ?? DEFAULT_LOGO);
  readonly areaUnitLabel = computed(() => AREA_UNITS[this.state().areaUnit].label);
  /** False when the last load from the API failed (cached or default values are shown). */
  readonly loadedFromServer = signal(false);

  constructor() { this.apply(this.state()); }

  /** Called once at start-up; waits at most 4 s so the site still renders when the API is down. */
  load(): Promise<void> {
    return firstValueFrom(this.api.get<AppSettings>('/settings').pipe(
      timeout(4000),
      tap(s => { this.set(s); this.loadedFromServer.set(true); }),
      map(() => undefined),
      catchError(() => of(undefined))
    ));
  }

  save(next: AppSettings): Observable<AppSettings> {
    const body = clean(next);
    const payload = { ...body, company: { ...body.company, whatsapp: body.company.whatsapp?.trim() || null } };
    return this.api.put<AppSettings>('/settings', payload).pipe(tap(s => this.set(s)));
  }

  reset(): Observable<AppSettings> {
    return this.api.delete<AppSettings>('/settings').pipe(tap(s => this.set(s)));
  }

  private set(s: AppSettings): void {
    const c = clean(s);
    safeStorage.setJson(CACHE_KEY, c);
    this.state.set(c);
    this.apply(c);
  }

  private apply(s: AppSettings): void {
    Object.assign(COMPANY, s.company);
    DISPLAY.priceStyle = s.priceStyle;
    DISPLAY.areaUnit = s.areaUnit;
  }
}

function clean(saved: Partial<AppSettings> | null): AppSettings {
  if (!saved || typeof saved !== 'object') return structuredClone(DEFAULT_SETTINGS);
  const company = { ...DEFAULT_COMPANY, ...(saved.company ?? {}) };
  company.whatsapp ??= '';
  return {
    company,
    logoDataUrl: typeof saved.logoDataUrl === 'string' && /^data:image\/(png|jpeg|webp);base64,/.test(saved.logoDataUrl) ? saved.logoDataUrl : null,
    priceStyle: saved.priceStyle === 'full' ? 'full' : 'lakh',
    areaUnit: saved.areaUnit && saved.areaUnit in AREA_UNITS ? saved.areaUnit : 'sqft'
  };
}
