import { Injectable, inject, signal, computed, effect, untracked } from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { HttpContext } from '@angular/common/http';
import { Meta, Title } from '@angular/platform-browser';
import { environment } from '../../../environments/environment';
import { safeStorage } from '../utils/storage';
import { PropertyCard } from '../models/models';
import { ApiClient, NO_REFRESH } from './api.service';
import { AuthService } from './auth.service';

export type ToastType = 'success' | 'error' | 'info' | 'warning';
export interface Toast { id: number; message: string; type: ToastType; }

/** Toast notifications rendered by <app-toast-host> (shared/components/overlays.component.ts). */
@Injectable({ providedIn: 'root' })
export class NotifyService {
  private seq = 0;
  private readonly _toasts = signal<Toast[]>([]);
  readonly toasts = this._toasts.asReadonly();

  success(message: string): void { this.show(message, 'success'); }
  error(message: string): void { this.show(message, 'error', 5500); }
  info(message: string): void { this.show(message, 'info'); }
  warning(message: string): void { this.show(message, 'warning', 4500); }

  dismiss(id: number): void { this._toasts.update(t => t.filter(x => x.id !== id)); }

  private show(message: string, type: ToastType, ms = 3500): void {
    const id = ++this.seq;
    this._toasts.update(t => [...t.slice(-3), { id, message, type }]);
    setTimeout(() => this.dismiss(id), ms);
  }
}

export interface ConfirmOptions {
  title?: string;
  message: string;
  confirmText?: string;
  cancelText?: string;
  danger?: boolean;
}

/** Promise-based confirmation dialog (rendered by <app-confirm-host>) used before every destructive action. */
@Injectable({ providedIn: 'root' })
export class ConfirmService {
  private readonly _pending = signal<(ConfirmOptions & { resolve: (v: boolean) => void }) | null>(null);
  readonly pending = this._pending.asReadonly();

  confirm(opts: ConfirmOptions): Promise<boolean> {
    this._pending()?.resolve(false);
    return new Promise(resolve => this._pending.set({ ...opts, resolve }));
  }

  answer(result: boolean): void {
    const p = this._pending();
    this._pending.set(null);
    p?.resolve(result);
  }
}

export interface SeoData {
  title: string;
  description?: string;
  image?: string | null;
  url?: string;
  type?: 'website' | 'article' | 'product';
  noIndex?: boolean;
  jsonLd?: object | null;
}

/** Page titles, meta description, canonical URL, Open Graph / Twitter tags and JSON-LD. */
@Injectable({ providedIn: 'root' })
export class SeoService {
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private readonly doc = inject(DOCUMENT);

  set(data: SeoData): void {
    const fullTitle = data.title.includes('PropertyPro') ? data.title : `${data.title} | PropertyPro`;
    const description = data.description ?? 'Buy, sell or rent verified properties in Ahmedabad with trusted agents and end-to-end support.';
    const url = environment.siteUrl + (data.url ?? this.doc.location?.pathname ?? '');
    this.title.setTitle(fullTitle);
    this.meta.updateTag({ name: 'description', content: description });
    this.meta.updateTag({ name: 'robots', content: data.noIndex ? 'noindex, nofollow' : 'index, follow' });
    this.meta.updateTag({ property: 'og:title', content: fullTitle });
    this.meta.updateTag({ property: 'og:description', content: description });
    this.meta.updateTag({ property: 'og:type', content: data.type ?? 'website' });
    this.meta.updateTag({ property: 'og:url', content: url });
    this.meta.updateTag({ name: 'twitter:title', content: fullTitle });
    this.meta.updateTag({ name: 'twitter:description', content: description });
    if (data.image) {
      this.meta.updateTag({ property: 'og:image', content: data.image });
      this.meta.updateTag({ name: 'twitter:image', content: data.image });
    }
    this.setCanonical(url);
    this.setJsonLd(data.jsonLd ?? null);
  }

  private setCanonical(url: string): void {
    let link = this.doc.head.querySelector<HTMLLinkElement>('link[rel="canonical"]');
    if (!link) {
      link = this.doc.createElement('link');
      link.rel = 'canonical';
      this.doc.head.appendChild(link);
    }
    link.href = url;
  }

  private setJsonLd(data: object | null): void {
    this.doc.head.querySelector('script[data-pp-jsonld]')?.remove();
    if (!data) return;
    const script = this.doc.createElement('script');
    script.type = 'application/ld+json';
    script.setAttribute('data-pp-jsonld', '');
    script.text = JSON.stringify(data);
    this.doc.head.appendChild(script);
  }
}

/**
 * Saved properties. Signed-in users' favourites are stored in SQL Server (PropertyFavorites via /api/favorites);
 * visitors who are not signed in keep them in this browser, and those are merged into the account on sign-in.
 */
@Injectable({ providedIn: 'root' })
export class FavouritesService {
  private readonly key = 'pp.favourites';
  private readonly auth = inject(AuthService);
  private readonly api = inject(ApiClient);
  private readonly _ids = signal<number[]>(safeStorage.getJson<number[]>(this.key, []));
  readonly ids = this._ids.asReadonly();
  readonly count = computed(() => this._ids().length);
  private syncedFor: number | null = null;

  constructor() {
    effect(() => {
      const user = this.auth.user();
      untracked(() => {
        if (!user) { this.syncedFor = null; this._ids.set(safeStorage.getJson<number[]>(this.key, [])); return; }
        if (this.syncedFor === user.id) return;
        this.syncedFor = user.id;
        const local = safeStorage.getJson<number[]>(this.key, []);
        const ctx = new HttpContext().set(NO_REFRESH, true);
        (local.length ? this.api.post<number[]>('/favorites/merge', { propertyIds: local }, ctx) : this.api.get<number[]>('/favorites'))
          .subscribe({ next: ids => { this._ids.set(ids); safeStorage.remove(this.key); }, error: () => undefined });
      });
    });
  }

  has(id: number): boolean { return this._ids().includes(id); }

  toggle(id: number): boolean {
    const adding = !this.has(id);
    const before = this._ids();
    const next = adding ? [...before, id] : before.filter(x => x !== id);
    this._ids.set(next);
    if (this.auth.isLoggedIn()) {
      const ctx = new HttpContext().set(NO_REFRESH, true);
      (adding ? this.api.post<void>(`/favorites/${id}`, {}, ctx) : this.api.delete<void>(`/favorites/${id}`))
        .subscribe({ error: () => this._ids.set(before) });
    } else {
      safeStorage.setJson(this.key, next);
    }
    return adding;
  }
}

/** Property comparison basket (max 3). */
@Injectable({ providedIn: 'root' })
export class CompareService {
  static readonly MAX = 3;
  private readonly key = 'pp.compare';
  private readonly _items = signal<Pick<PropertyCard, 'id' | 'title' | 'coverImageUrl' | 'locality'>[]>(safeStorage.getJson(this.key, []));
  readonly items = this._items.asReadonly();
  readonly count = computed(() => this._items().length);

  has(id: number): boolean { return this._items().some(i => i.id === id); }

  /** Returns false when the basket is full. */
  toggle(p: Pick<PropertyCard, 'id' | 'title' | 'coverImageUrl' | 'locality'>): boolean {
    if (this.has(p.id)) {
      this.save(this._items().filter(i => i.id !== p.id));
      return true;
    }
    if (this._items().length >= CompareService.MAX) return false;
    this.save([...this._items(), { id: p.id, title: p.title, coverImageUrl: p.coverImageUrl, locality: p.locality }]);
    return true;
  }

  remove(id: number): void { this.save(this._items().filter(i => i.id !== id)); }
  clear(): void { this.save([]); }

  private save(items: Pick<PropertyCard, 'id' | 'title' | 'coverImageUrl' | 'locality'>[]): void {
    this._items.set(items);
    safeStorage.setJson(this.key, items);
  }
}

/** Remembers the last property-search filters (session only) so detail pages can link "Back to results". */
@Injectable({ providedIn: 'root' })
export class SearchMemoryService {
  private readonly key = 'pp.lastSearch';
  private readonly _params = signal<Record<string, string>>(this.read());
  readonly params = this._params.asReadonly();

  remember(params: Record<string, string>): void {
    this._params.set(params);
    try { sessionStorage.setItem(this.key, JSON.stringify(params)); } catch { /* storage unavailable */ }
  }

  private read(): Record<string, string> {
    try {
      const raw = sessionStorage.getItem(this.key);
      const v = raw ? JSON.parse(raw) : {};
      return v && typeof v === 'object' && !Array.isArray(v) ? v : {};
    } catch { return {}; }
  }
}
