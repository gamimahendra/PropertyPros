import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Subject, catchError, debounceTime, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { PropertyCardComponent } from '../../../shared/components/property-card.component';
import { PropertyFilterComponent } from '../../../shared/components/property-filter.component';
import { MapViewComponent } from '../../../shared/components/map-view.component';
import { EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PagerComponent } from '../../../shared/components/ui.components';
import { PublicApi } from '../../../core/services/data.services';
import { SearchMemoryService, SeoService } from '../../../core/services/ui.services';
import { PagedResult, PropertyCard, PropertySearchQuery } from '../../../core/models/models';
import { FURNISHING_LABELS, POSSESSION_LABELS, PROPERTY_TYPE_LABELS, formatPrice } from '../../../core/utils/format';
import { EMPTY_QUERY, paramsToQuery, queryToParams } from '../../../core/utils/search-params';

type ViewMode = 'grid' | 'list' | 'map';
interface Chip { key: string; label: string; patch: Partial<PropertySearchQuery>; }

@Component({
  selector: 'app-property-search',
  imports: [RouterLink, IconComponent, PropertyCardComponent, PropertyFilterComponent, MapViewComponent,
    EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PagerComponent],
  templateUrl: './property-search.component.html',
  styleUrl: './property-search.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PropertySearchComponent {
  private readonly api = inject(PublicApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly seo = inject(SeoService);

  readonly pageSize = 12;
  readonly lookups = toSignal(this.api.lookups().pipe(catchError(() => of(null))), { initialValue: null });
  readonly query = toSignal(this.route.queryParams.pipe(map(paramsToQuery)), { initialValue: EMPTY_QUERY });
  readonly view = signal<ViewMode>((this.route.snapshot.queryParams['view'] as ViewMode) ?? 'grid');
  readonly drawerOpen = signal(false);
  readonly hoveredId = signal<number | null>(null);
  readonly reload = signal(0);
  readonly searchText = signal(this.route.snapshot.queryParams['q'] ?? '');
  private readonly typed = new Subject<string>();

  readonly sortOptions = [
    { id: 'latest', name: 'Newest' }, { id: 'featured', name: 'Featured' }, { id: 'price_asc', name: 'Price: Low to High' },
    { id: 'price_desc', name: 'Price: High to Low' }, { id: 'area_desc', name: 'Largest Area' }, { id: 'popular', name: 'Popularity' },
  ];

  private readonly state$ = toObservable(computed(() => ({ q: this.query(), r: this.reload(), mapMode: this.view() === 'map' }))).pipe(
    switchMap(({ q, mapMode }) =>
      this.api.search({ ...q, pageSize: mapMode ? 60 : this.pageSize, page: mapMode ? 1 : q.page }).pipe(
        map(res => ({ loading: false, error: false, res })),
        catchError(() => of({ loading: false, error: true, res: null as PagedResult<PropertyCard> | null })),
        startWith({ loading: true, error: false, res: null as PagedResult<PropertyCard> | null })
      ))
  );
  readonly state = toSignal(this.state$, { initialValue: { loading: true, error: false, res: null as PagedResult<PropertyCard> | null } });
  private readonly lastResult = signal<PagedResult<PropertyCard> | null>(null);
  readonly result = computed(() => this.state().res ?? this.lastResult());

  readonly mapParams = computed(() => queryToParams(this.query()));
  readonly showingFrom = computed(() => { const r = this.result(); return r && r.totalCount ? (r.page - 1) * r.pageSize + 1 : 0; });
  readonly showingTo = computed(() => { const r = this.result(); return r ? Math.min(r.page * r.pageSize, r.totalCount) : 0; });

  readonly heading = computed(() => {
    const q = this.query();
    const what = q.types?.length === 1 ? PROPERTY_TYPE_LABELS[q.types[0]!] + 's' : q.category === 'commercial' ? 'Commercial Properties' : q.isProject ? 'New Projects' : 'Properties';
    const purpose = q.purpose === 'Rent' ? ' for Rent' : q.purpose === 'Sale' ? ' for Sale' : '';
    const locs = (q.localityIds ?? []).map(id => this.lookups()?.localities.find(l => l.id === id)?.name).filter(Boolean);
    return `${what}${purpose} in ${locs.length === 1 ? locs[0] : 'Ahmedabad & Gandhinagar'}`;
  });

  readonly chips = computed<Chip[]>(() => {
    const q = this.query(), lk = this.lookups(), out: Chip[] = [];
    if (q.purpose) out.push({ key: 'purpose', label: q.purpose === 'Rent' ? 'Rent' : 'Buy', patch: { purpose: null } });
    if (q.category) out.push({ key: 'category', label: 'Commercial', patch: { category: null } });
    if (q.isProject) out.push({ key: 'project', label: 'New Projects', patch: { isProject: null } });
    q.types?.forEach(t => out.push({ key: 't' + t, label: PROPERTY_TYPE_LABELS[t], patch: { types: q.types!.filter(x => x !== t) } }));
    q.localityIds?.forEach(id => out.push({ key: 'l' + id, label: lk?.localities.find(l => l.id === id)?.name ?? 'Location', patch: { localityIds: q.localityIds!.filter(x => x !== id) } }));
    q.bhk?.forEach(b => out.push({ key: 'b' + b, label: `${b === 4 ? '4+' : b} BHK`, patch: { bhk: q.bhk!.filter(x => x !== b) } }));
    if (q.minPrice || q.maxPrice) out.push({ key: 'price', label: `${q.minPrice ? formatPrice(q.minPrice) : 'Any'} – ${q.maxPrice ? formatPrice(q.maxPrice) : 'Any'}`, patch: { minPrice: null, maxPrice: null } });
    if (q.minArea || q.maxArea) out.push({ key: 'area', label: `${q.minArea ?? 0} – ${q.maxArea ?? '∞'} sq.ft`, patch: { minArea: null, maxArea: null } });
    q.furnishing?.forEach(f => out.push({ key: 'f' + f, label: FURNISHING_LABELS[f], patch: { furnishing: q.furnishing!.filter(x => x !== f) } }));
    q.amenityIds?.forEach(id => out.push({ key: 'a' + id, label: lk?.amenities.find(a => a.id === id)?.name ?? 'Amenity', patch: { amenityIds: q.amenityIds!.filter(x => x !== id) } }));
    if (q.possession) out.push({ key: 'pos', label: POSSESSION_LABELS[q.possession], patch: { possession: null } });
    if (q.verified) out.push({ key: 'ver', label: 'Verified only', patch: { verified: null } });
    if (q.q) out.push({ key: 'q', label: `“${q.q}”`, patch: { q: '' } });
    return out;
  });

  constructor() {
    const memory = inject(SearchMemoryService);
    this.route.queryParams.pipe(takeUntilDestroyed()).subscribe(p => memory.remember(p as Record<string, string>));
    this.typed.pipe(debounceTime(350), distinctUntilChanged()).subscribe(text => this.update({ q: text }, true));
    effect(() => {
      const r = this.state().res;
      if (r) untracked(() => this.lastResult.set(r));
    });
    effect(() => {
      const heading = this.heading();
      const total = this.state().res?.totalCount;
      untracked(() => this.seo.set({
        title: heading,
        description: `${total ?? 'Browse'} verified ${heading.toLowerCase()} with photos, prices, floor plans and trusted agents on PropertyPro.`,
        url: '/properties'
      }));
    });
  }

  onType(text: string): void {
    this.searchText.set(text);
    this.typed.next(text);
  }

  update(patch: Partial<PropertySearchQuery>, replace = false): void {
    const next = { ...this.query(), ...patch, page: 'page' in patch ? patch.page : 1 };
    this.router.navigate([], { queryParams: { ...queryToParams(next), view: this.view() === 'grid' ? null : this.view() }, replaceUrl: replace });
  }

  clearAll(): void {
    this.searchText.set('');
    this.router.navigate([], { queryParams: { view: this.view() === 'grid' ? null : this.view() } });
  }

  setView(v: ViewMode): void {
    this.view.set(v);
    this.router.navigate([], { queryParams: { view: v === 'grid' ? null : v }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  goToPage(p: number): void {
    this.update({ page: p });
    if (typeof window !== 'undefined') window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  selectFromMap(id: number): void {
    this.hoveredId.set(id);
    document.getElementById('res-' + id)?.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
  }
}
