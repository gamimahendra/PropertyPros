import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { toObservable } from '@angular/core/rxjs-interop';
import { catchError, map, of, switchMap, startWith } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { PropertyCardComponent, ImgFallbackDirective } from '../../../shared/components/property-card.component';
import { AgentCardComponent } from '../../../shared/components/agent-card.component';
import { EmptyStateComponent, LoadingStateComponent } from '../../../shared/components/ui.components';
import { PublicApi } from '../../../core/services/data.services';
import { SeoService } from '../../../core/services/ui.services';
import { PropertySearchQuery, PropertyType } from '../../../core/models/models';
import { COMMERCIAL_TYPES, PROPERTY_TYPE_LABELS, RESIDENTIAL_TYPES, imageUrl } from '../../../core/utils/format';
import { RENT_BUDGETS, SALE_BUDGETS, queryToParams } from '../../../core/utils/search-params';
import { COMPANY } from '../../../core/config/company';
import { HERO_IMAGE, CATEGORY_IMAGES } from '../../../core/config/media';

type Tab = 'buy' | 'rent' | 'commercial';

@Component({
  selector: 'app-home',
  imports: [RouterLink, IconComponent, PropertyCardComponent, ImgFallbackDirective, AgentCardComponent, LoadingStateComponent, EmptyStateComponent],
  templateUrl: './home.component.html',
  styleUrl: './home.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class HomeComponent {
  private readonly api = inject(PublicApi);
  private readonly router = inject(Router);

  readonly heroImage = imageUrl(HERO_IMAGE, 1920);
  readonly company = COMPANY;
  readonly tab = signal<Tab>('buy');
  readonly locationId = signal<number | null>(null);
  readonly type = signal<PropertyType | null>(null);
  readonly bhk = signal<number | null>(null);
  readonly budget = signal('any');

  readonly lookups = toSignal(this.api.lookups().pipe(catchError(() => of(null))), { initialValue: null });
  readonly stats = toSignal(this.api.stats().pipe(catchError(() => of(null))), { initialValue: null });
  readonly featured = toSignal(
    this.api.search({ featured: true, sort: 'featured', pageSize: 8 }).pipe(map(r => ({ items: r.items, error: false })), catchError(() => of({ items: [], error: true }))),
    { initialValue: null }
  );
  readonly latestPurpose = signal<'Sale' | 'Rent' | null>(null);
  readonly latest = toSignal(toObservable(this.latestPurpose).pipe(
    switchMap(purpose => this.api.search({ purpose, sort: 'latest', pageSize: 4 }).pipe(map(r => r.items), catchError(() => of([])), startWith(null)))
  ), { initialValue: null });
  readonly agents = toSignal(this.api.agents().pipe(map(a => a.slice(0, 4)), catchError(() => of([]))), { initialValue: null });

  readonly tabs: { id: Tab; label: string }[] = [
    { id: 'buy', label: 'Buy' }, { id: 'rent', label: 'Rent' }, { id: 'commercial', label: 'Commercial' }
  ];
  readonly bhkOptions = [{ id: null, name: 'Any BHK' }, { id: 1, name: '1 BHK' }, { id: 2, name: '2 BHK' }, { id: 3, name: '3 BHK' }, { id: 4, name: '4+ BHK' }];
  readonly locationOptions = computed(() => [{ id: null as number | null, name: 'All locations' }, ...(this.lookups()?.localities ?? []).map(l => ({ id: l.id as number | null, name: l.name }))]);
  readonly typeOptions = computed(() => {
    const list = this.tab() === 'commercial' ? COMMERCIAL_TYPES : [...RESIDENTIAL_TYPES, 'Plot' as PropertyType];
    return [{ id: null as PropertyType | null, name: 'All types' }, ...list.map(t => ({ id: t as PropertyType | null, name: PROPERTY_TYPE_LABELS[t] }))];
  });
  readonly budgetOptions = computed(() => (this.tab() === 'rent' ? RENT_BUDGETS : SALE_BUDGETS));
  readonly popularLocalities = computed(() => [...(this.lookups()?.localities ?? [])].filter(l => l.count > 0).sort((a, b) => b.count - a.count || a.name.localeCompare(b.name)).slice(0, 12));

  readonly categories = [
    { title: 'Apartment', sub: 'Modern apartments for families', img: CATEGORY_IMAGES.apartment, query: { types: 'Apartment' } },
    { title: 'Villa', sub: 'Premium villas with luxury', img: CATEGORY_IMAGES.villa, query: { types: 'Villa,IndependentHouse' } },
    { title: 'Commercial', sub: 'Office, retail & showrooms', img: CATEGORY_IMAGES.commercial, query: { category: 'commercial' } },
    { title: 'Plot & Land', sub: 'Investment opportunities', img: CATEGORY_IMAGES.plot, query: { types: 'Plot' } },
  ];

  readonly why = [
    { icon: 'shield-check', title: 'Verified listings', text: 'Ownership, approvals and RERA details are checked before a listing goes live.' },
    { icon: 'rupee', title: 'Transparent pricing', text: 'Prices backed by recent transactions in the same society and locality.' },
    { icon: 'calendar-check', title: 'Hassle-free site visits', text: 'Book a slot online and an agent accompanies you to every property.' },
    { icon: 'calculator', title: 'Loan & EMI guidance', text: 'Compare home-loan options and plan your EMI before you commit.' },
    { icon: 'file-text', title: 'Paperwork handled', text: 'Agreement drafting, registration and society NOC support end to end.' },
    { icon: 'handshake', title: 'Local experts', text: 'Agents who live and work in the neighbourhoods they recommend.' },
  ];

  readonly trust = [
    { icon: 'shield-check', title: 'Verified Listings', text: 'Every listing checked for title & documents' },
    { icon: 'users', title: 'Trusted Agents', text: 'RERA-registered local experts' },
    { icon: 'rupee', title: 'Best Price', text: 'Transparent, market-backed pricing' },
    { icon: 'handshake', title: 'End-to-End Support', text: 'Site visits, loans & paperwork' },
  ];

  constructor() {
    inject(SeoService).set({
      title: 'PropertyPro — Find Your Perfect Property in Ahmedabad & Gandhinagar',
      description: 'Find verified apartments, villas, plots and commercial spaces in Bopal, Shela, SG Highway, Prahlad Nagar and across Ahmedabad with trusted agents.',
      url: '/',
      image: this.heroImage,
      jsonLd: {
        '@context': 'https://schema.org', '@type': 'RealEstateAgent', name: COMPANY.name, telephone: COMPANY.phone, email: COMPANY.email,
        address: { '@type': 'PostalAddress', streetAddress: COMPANY.address, addressLocality: 'Ahmedabad', addressRegion: 'Gujarat', addressCountry: 'IN' }
      }
    });
  }

  img(url: string, w = 600): string { return imageUrl(url, w); }

  selectTab(t: Tab): void {
    this.tab.set(t);
    this.budget.set('any');
    this.type.set(null);
    if (t === 'commercial') this.bhk.set(null);
  }

  /** Arrow-key navigation between the Buy / Rent / Commercial tabs (WAI-ARIA tabs pattern). */
  onTabKey(e: KeyboardEvent): void {
    const i = this.tabs.findIndex(t => t.id === this.tab());
    const next = e.key === 'ArrowRight' ? (i + 1) % this.tabs.length : e.key === 'ArrowLeft' ? (i + this.tabs.length - 1) % this.tabs.length : -1;
    if (next < 0) return;
    e.preventDefault();
    this.selectTab(this.tabs[next]!.id);
    (document.getElementById('hero-tab-' + this.tabs[next]!.id) as HTMLElement | null)?.focus();
  }

  readonly buyRent = [
    { title: 'Buying a home?', text: 'Own a verified apartment, villa or plot with transparent pricing, home-loan guidance and complete paperwork support.',
      points: ['RERA & title checked listings', 'EMI planning before you shortlist', 'Registration & loan assistance'], cta: 'Browse homes for sale', query: { purpose: 'Sale' }, tone: 'buy' },
    { title: 'Looking to rent?', text: 'Move into furnished or semi-furnished homes near offices, metro and schools — with clear rent, deposit and maintenance.',
      points: ['Owner-verified rentals', 'Visit on your schedule', 'Rent agreement support'], cta: 'Browse rentals', query: { purpose: 'Rent' }, tone: 'rent' },
  ];

  numOrNull(e: Event): number | null { const v = (e.target as HTMLSelectElement).value; return v ? Number(v) : null; }
  strOrNull<T extends string>(e: Event): T | null { return ((e.target as HTMLSelectElement).value || null) as T | null; }

  search(): void {
    const t = this.tab();
    const budget = this.budgetOptions().find(b => b.id === this.budget());
    const q: PropertySearchQuery = {
      purpose: t === 'rent' ? 'Rent' : t === 'buy' ? 'Sale' : null,
      category: t === 'commercial' ? 'commercial' : null,
      localityIds: this.locationId() ? [this.locationId()!] : [],
      types: this.type() ? [this.type()!] : [],
      bhk: this.bhk() && t !== 'commercial' ? [this.bhk()!] : [],
      minPrice: budget?.min ?? null,
      maxPrice: budget?.max ?? null,
    };
    this.router.navigate(['/properties'], { queryParams: queryToParams(q) });
  }
}
