import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { BehaviorSubject, catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { ImgFallbackDirective } from '../../../shared/components/property-card.component';
import { EmptyStateComponent, ErrorStateComponent, LoadingStateComponent } from '../../../shared/components/ui.components';
import { EnquiryDialogService } from '../../../shared/components/enquiry-dialog.service';
import { PublicApi } from '../../../core/services/data.services';
import { CompareService, SeoService } from '../../../core/services/ui.services';
import { PropertyDetail } from '../../../core/models/models';
import { FURNISHING_LABELS, POSSESSION_LABELS, PROPERTY_TYPE_LABELS, formatArea, imageUrl, listingPrice, whatsappLink } from '../../../core/utils/format';

interface Row { label: string; values: string[]; best?: number; }

@Component({
  selector: 'app-compare',
  imports: [RouterLink, IconComponent, ImgFallbackDirective, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent],
  templateUrl: './compare.component.html',
  styleUrl: './compare.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class CompareComponent {
  private readonly api = inject(PublicApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly compare = inject(CompareService);
  readonly dialog = inject(EnquiryDialogService);

  private readonly reload$ = new BehaviorSubject(0);
  readonly state = toSignal(combineLatest([this.route.queryParamMap, this.reload$]).pipe(
    map(([p]) => (p.get('ids') ?? this.compare.items().map(i => i.id).join(',')).split(',').map(Number).filter(n => n > 0).slice(0, 3)),
    switchMap(ids => ids.length === 0 ? of({ status: 'empty' as const, items: [] as PropertyDetail[] }) :
      this.api.compare(ids).pipe(
        map(items => ({ status: 'ready' as const, items })),
        catchError(() => of({ status: 'error' as const, items: [] as PropertyDetail[] })),
        startWith({ status: 'loading' as const, items: [] as PropertyDetail[] })))
  ), { initialValue: { status: 'loading' as const, items: [] as PropertyDetail[] } });

  readonly items = computed(() => this.state().items);

  readonly rows = computed<Row[]>(() => {
    const ps = this.items();
    if (!ps.length) return [];
    const idxMin = (vals: (number | null)[]) => { const v = vals.map(x => x ?? Infinity); const m = Math.min(...v); return isFinite(m) && ps.length > 1 ? v.indexOf(m) : undefined; };
    const idxMax = (vals: (number | null)[]) => { const v = vals.map(x => x ?? -Infinity); const m = Math.max(...v); return isFinite(m) && ps.length > 1 ? v.indexOf(m) : undefined; };
    const ppsf = ps.map(p => (p.purpose === 'Sale' && p.areaSqFt ? Math.round(p.price / p.areaSqFt) : null));
    return [
      { label: 'Price', values: ps.map(p => listingPrice(p)), best: idxMin(ps.map(p => p.price)) },
      { label: 'Price / sq.ft', values: ppsf.map(v => (v ? `₹ ${v.toLocaleString('en-IN')}` : '—')), best: idxMin(ppsf) },
      { label: 'Area', values: ps.map(p => formatArea(p.areaSqFt)), best: idxMax(ps.map(p => p.areaSqFt)) },
      { label: 'Type', values: ps.map(p => PROPERTY_TYPE_LABELS[p.propertyType]) },
      { label: 'BHK', values: ps.map(p => (p.bhk ? `${p.bhk} BHK` : '—')), best: idxMax(ps.map(p => p.bhk)) },
      { label: 'Bathrooms', values: ps.map(p => p.bathrooms?.toString() ?? '—'), best: idxMax(ps.map(p => p.bathrooms)) },
      { label: 'Parking', values: ps.map(p => p.parking?.toString() ?? '—'), best: idxMax(ps.map(p => p.parking)) },
      { label: 'Floor', values: ps.map(p => (p.floor !== null ? `${p.floor === 0 ? 'Ground' : p.floor} of ${p.totalFloors ?? '—'}` : '—')) },
      { label: 'Furnishing', values: ps.map(p => (p.furnishing ? FURNISHING_LABELS[p.furnishing] : '—')) },
      { label: 'Possession', values: ps.map(p => POSSESSION_LABELS[p.possession]) },
      { label: 'Location', values: ps.map(p => `${p.locality}, ${p.city}`) },
      { label: 'Nearest Metro', values: ps.map(p => { const m = p.nearbyPlaces.find(n => n.category === 'Metro'); return m ? `${m.distanceKm} km` : '> 5 km'; }) },
      { label: 'Verified', values: ps.map(p => (p.isVerified ? 'Yes' : 'No')) },
    ];
  });

  readonly amenityRows = computed(() => {
    const ps = this.items();
    const names = [...new Set(ps.flatMap(p => p.amenities.map(a => a.name)))].sort();
    return names.map(n => ({ name: n, has: ps.map(p => p.amenities.some(a => a.name === n)) }));
  });

  constructor() {
    inject(SeoService).set({ title: 'Compare Properties', description: 'Compare price, area, BHK, amenities and location side by side.', url: '/compare', noIndex: true });
  }

  cover(p: PropertyDetail): string { return imageUrl(p.media.find(m => m.isCover)?.url ?? p.media[0]?.url ?? null, 500); }
  price(p: PropertyDetail): string { return listingPrice(p); }
  wa(p: PropertyDetail): string { return whatsappLink(p.agent?.whatsApp ?? p.agent?.phone, `Hi, I'm comparing "${p.title}" (${p.propertyCode}). Please share details.`); }

  retry(): void { this.reload$.next(this.reload$.value + 1); }

  remove(id: number): void {
    this.compare.remove(id);
    const ids = this.items().map(p => p.id).filter(x => x !== id);
    this.router.navigate([], { queryParams: { ids: ids.join(',') || null } });
  }
}
