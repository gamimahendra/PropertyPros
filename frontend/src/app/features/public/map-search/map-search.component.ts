import { ChangeDetectionStrategy, Component, ViewChild, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { catchError, debounceTime, map, of, startWith, switchMap } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { PropertyCardComponent, ImgFallbackDirective } from '../../../shared/components/property-card.component';
import { MapBounds, MapViewComponent } from '../../../shared/components/map-view.component';
import { EmptyStateComponent, ErrorStateComponent, LoadingStateComponent } from '../../../shared/components/ui.components';
import { PublicApi } from '../../../core/services/data.services';
import { SeoService } from '../../../core/services/ui.services';
import { NearbyCategory, NearbyPlace, PagedResult, PropertyCard, PropertySearchQuery, PropertyType } from '../../../core/models/models';
import { NEARBY_LABELS, PROPERTY_TYPE_LABELS, imageUrl, listingPrice, whatsappLink } from '../../../core/utils/format';
import { RENT_BUDGETS, SALE_BUDGETS, paramsToQuery, queryToParams } from '../../../core/utils/search-params';
import { environment } from '../../../../environments/environment';

/** Map-first discovery (Layout 2): price markers, synced list, selected-property preview and nearby-place layers. */
@Component({
  selector: 'app-map-search',
  imports: [RouterLink, IconComponent, PropertyCardComponent, ImgFallbackDirective, MapViewComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent],
  templateUrl: './map-search.component.html',
  styleUrl: './map-search.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class MapSearchComponent {
  private readonly api = inject(PublicApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  @ViewChild(MapViewComponent) mapView?: MapViewComponent;

  readonly filters = signal<PropertySearchQuery>(paramsToQuery(this.route.snapshot.queryParams));
  readonly bounds = signal<MapBounds | null>(null);
  readonly pendingBounds = signal<MapBounds | null>(null);
  readonly selectedId = signal<number | null>(null);
  readonly poiCats = signal<NearbyCategory[]>([]);
  readonly mobileView = signal<'map' | 'list'>('map');
  readonly retry = signal(0);

  readonly poiOptions: NearbyCategory[] = ['School', 'Hospital', 'Metro', 'Mall'];
  readonly poiLabels = NEARBY_LABELS;
  readonly typeOptions = [{ id: null, name: 'All types' }, ...(Object.keys(PROPERTY_TYPE_LABELS) as PropertyType[]).map(t => ({ id: t as PropertyType | null, name: PROPERTY_TYPE_LABELS[t] }))];
  readonly budgetOptions = computed(() => (this.filters().purpose === 'Rent' ? RENT_BUDGETS : SALE_BUDGETS));
  readonly budgetId = computed(() => this.budgetOptions().find(b => b.min === (this.filters().minPrice ?? null) && b.max === (this.filters().maxPrice ?? null))?.id ?? 'any');

  readonly state = toSignal(
    toObservable(computed(() => ({ f: this.filters(), b: this.bounds(), r: this.retry() }))).pipe(
      debounceTime(150),
      switchMap(({ f, b }) => this.api.search({ ...f, ...(b ?? {}), page: 1, pageSize: 100, sort: f.sort || 'featured' }).pipe(
        map(res => ({ loading: false, error: false, res })),
        catchError(() => of({ loading: false, error: true, res: null as PagedResult<PropertyCard> | null })),
        startWith({ loading: true, error: false, res: null as PagedResult<PropertyCard> | null })))
    ), { initialValue: { loading: true, error: false, res: null as PagedResult<PropertyCard> | null } }
  );
  private lastItems: PropertyCard[] = [];
  readonly items = computed(() => { const r = this.state().res; if (r) this.lastItems = r.items; return r?.items ?? this.lastItems; });
  readonly selected = computed(() => this.items().find(p => p.id === this.selectedId()) ?? null);

  private readonly poiCenter = signal<[number, number]>(environment.map.defaultCenter);
  readonly pois = toSignal(
    toObservable(computed(() => ({ cats: this.poiCats(), c: this.poiCenter() }))).pipe(
      switchMap(({ cats, c }) => cats.length === 0 ? of([] as NearbyPlace[]) :
        this.api.nearby(c[0], c[1], null, 8).pipe(map(list => list.filter(n => cats.includes(n.category))), catchError(() => of([] as NearbyPlace[]))))
    ), { initialValue: [] as NearbyPlace[] }
  );

  constructor() {
    inject(SeoService).set({ title: 'Map Search — Properties near you in Ahmedabad', description: 'Explore verified listings on the map with prices, schools, hospitals, metro stations and malls nearby.', url: '/map-search' });
  }

  patch(p: Partial<PropertySearchQuery>): void {
    this.filters.set({ ...this.filters(), ...p });
    this.router.navigate([], { queryParams: queryToParams(this.filters()), replaceUrl: true });
  }

  setBudget(id: string): void {
    const b = this.budgetOptions().find(o => o.id === id);
    this.patch({ minPrice: b?.min ?? null, maxPrice: b?.max ?? null });
  }

  onBounds(b: MapBounds): void {
    this.pendingBounds.set(b);
    this.poiCenter.set([(b.north + b.south) / 2, (b.east + b.west) / 2]);
  }

  searchThisArea(): void {
    this.bounds.set(this.pendingBounds());
    this.pendingBounds.set(null);
  }

  resetArea(): void {
    this.bounds.set(null);
    this.pendingBounds.set(null);
    setTimeout(() => this.mapView?.fit(), 300);
  }

  togglePoi(c: NearbyCategory): void {
    const cur = this.poiCats();
    this.poiCats.set(cur.includes(c) ? cur.filter(x => x !== c) : [...cur, c]);
  }

  select(id: number): void {
    this.selectedId.set(id);
    document.getElementById('ms-' + id)?.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
  }

  setMobileView(v: 'map' | 'list'): void {
    this.mobileView.set(v);
    if (v === 'map') this.mapView?.invalidate();
  }

  img(u: string | null): string { return imageUrl(u, 400); }
  price(p: PropertyCard): string { return listingPrice(p); }
  wa(p: PropertyCard): string { return whatsappLink(p.agentWhatsApp ?? p.agentPhone, `Hi, I'm interested in "${p.title}" (${p.propertyCode}).`); }
}
