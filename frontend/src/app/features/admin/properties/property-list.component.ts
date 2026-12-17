import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, firstValueFrom, of } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import {
  EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, SortHeaderComponent, StatusBadgeComponent, TableFooterComponent
} from '../../../shared/components/ui.components';
import { ImgFallbackDirective } from '../../../shared/components/property-card.component';
import { AdminApi, PropertyApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { ConfirmService, NotifyService, SeoService } from '../../../core/services/ui.services';
import { PropertyCard, PropertyPurpose, PropertyStatus, PropertyType } from '../../../core/models/models';
import { PROPERTY_STATUS_LABELS, PROPERTY_TYPE_LABELS, formatArea, imageUrl, listingPrice } from '../../../core/utils/format';
import { problemMessage } from '../../../core/utils/errors';
import { OPTS, loadOnChange } from '../shared/admin-helpers';

@Component({
  selector: 'app-property-list',
  imports: [RouterLink, IconComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, SortHeaderComponent,
    StatusBadgeComponent, TableFooterComponent, ImgFallbackDirective],
  templateUrl: './property-list.component.html',
  styleUrl: './property-list.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PropertyListComponent {
  private readonly api = inject(PropertyApi);
  private readonly admin = inject(AdminApi);
  private readonly notify = inject(NotifyService);
  private readonly confirm = inject(ConfirmService);
  private readonly router = inject(Router);
  readonly auth = inject(AuthService);
  readonly opts = OPTS;
  readonly typeLabels = PROPERTY_TYPE_LABELS;

  private readonly qp = inject(ActivatedRoute).snapshot.queryParamMap;
  readonly q = signal(this.qp.get('q') ?? '');
  readonly status = signal<PropertyStatus | null>((this.qp.get('status') as PropertyStatus) ?? null);
  readonly type = signal<PropertyType | null>(null);
  /** Listing purpose filter: Buy (sale), Rent, or Commercial (office / shop / warehouse, sale or lease). */
  readonly purpose = signal<PropertyPurpose | 'Commercial' | null>(null);
  readonly minPrice = signal<number | null>(null);
  readonly maxPrice = signal<number | null>(null);
  readonly featuredOnly = signal(false);
  readonly agentId = signal<number | null>(null);
  readonly sort = signal('-createdDate');
  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly menuFor = signal<number | null>(null);

  readonly agents = toSignal(this.admin.lookups().pipe(catchError(() => of(null))), { initialValue: null });
  readonly counts = loadOnChange(signal(0), () => this.api.counts());
  readonly statusTabs: { id: PropertyStatus | null; label: string }[] = [
    { id: null, label: 'All' }, { id: 'Available', label: 'Available' }, { id: 'UnderOffer', label: 'Under Offer' }, { id: 'Draft', label: 'Draft' },
    { id: 'Sold', label: 'Sold' }, { id: 'Rented', label: 'Rented' }, { id: 'Inactive', label: 'Inactive' }
  ];
  readonly sortOptions = [
    { id: '-createdDate', name: 'Newest first' }, { id: 'createdDate', name: 'Oldest first' }, { id: 'price', name: 'Price: low to high' },
    { id: '-price', name: 'Price: high to low' }, { id: 'title', name: 'Title A–Z' }, { id: '-title', name: 'Title Z–A' }
  ];

  private readonly sortKey = computed(() => {
    const s = this.sort();
    const map: Record<string, string> = { createdDate: 'oldest', '-createdDate': 'latest', price: 'price_asc', '-price': 'price_desc', title: 'title', '-title': 'title_desc', '-viewCount': 'popular', viewCount: 'popular' };
    return map[s] ?? 'latest';
  });
  private readonly params = computed(() => ({
    q: this.q(), status: this.status(), types: this.type() ? [this.type()!] : [],
    purpose: this.purpose() === 'Commercial' ? null : this.purpose() as PropertyPurpose | null,
    category: this.purpose() === 'Commercial' ? 'commercial' as const : this.purpose() === 'Sale' || this.purpose() === 'Rent' ? 'residential' as const : null,
    minPrice: this.minPrice(), maxPrice: this.maxPrice(), featured: this.featuredOnly() || null, agentId: this.agentId(),
    sort: this.sortKey(), page: this.page(), pageSize: this.pageSize()
  }));
  readonly state = loadOnChange(this.params, p => this.api.list(p));
  readonly result = computed(() => this.state().data);
  readonly hasFilters = computed(() => !!(this.q() || this.type() || this.purpose() || this.agentId() || this.minPrice() !== null || this.maxPrice() !== null || this.featuredOnly() || this.status() || this.sort() !== '-createdDate'));
  readonly priceError = computed(() => (this.minPrice() !== null && this.maxPrice() !== null && this.minPrice()! > this.maxPrice()! ? 'Min price is higher than max price' : null));

  constructor() { inject(SeoService).set({ title: 'Properties', noIndex: true }); }

  private timer?: ReturnType<typeof setTimeout>;
  onSearch(v: string): void { clearTimeout(this.timer); this.timer = setTimeout(() => { this.q.set(v); this.page.set(1); }, 250); }
  set<T>(sig: { set(v: T): void }, v: T): void { sig.set(v); this.page.set(1); }
  sel(e: Event): string | null { return (e.target as HTMLSelectElement).value || null; }
  clear(): void {
    this.q.set(''); this.type.set(null); this.purpose.set(null); this.agentId.set(null); this.minPrice.set(null); this.maxPrice.set(null);
    this.featuredOnly.set(false); this.status.set(null); this.sort.set('-createdDate'); this.page.set(1);
  }
  /** Price inputs: empty → no limit; negative values are ignored. */
  setPrice(sig: { set(v: number | null): void }, raw: string): void {
    const n = raw.trim() === '' ? null : Number(raw);
    sig.set(n === null || isNaN(n) || n < 0 ? null : n);
    this.page.set(1);
  }
  listedDate(iso: string): string { return new Date(iso).toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' }); }

  img(u: string | null): string { return imageUrl(u, 160); }
  price(p: PropertyCard): string { return listingPrice(p); }
  area(v: number): string { return formatArea(v); }
  count(id: PropertyStatus | null): number | null { const c = this.counts().data; return c ? c[id ?? 'All'] : null; }

  setStatus(p: PropertyCard, s: PropertyStatus): void {
    this.menuFor.set(null);
    this.api.setStatus(p.id, s).subscribe({ next: () => this.notify.success(`${p.propertyCode} marked ${PROPERTY_STATUS_LABELS[s]}`), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }

  toggleFlag(p: PropertyCard, flag: 'isVerified' | 'isFeatured'): void {
    this.menuFor.set(null);
    this.api.setFlag(p.id, flag, !p[flag]).subscribe({
      next: () => this.notify.success(flag === 'isVerified' ? (p.isVerified ? 'Verification removed' : 'Marked as verified') : (p.isFeatured ? 'Removed from featured' : 'Added to featured')),
      error: e => this.notify.error(problemMessage(e) ?? 'Failed')
    });
  }

  async remove(p: PropertyCard): Promise<void> {
    this.menuFor.set(null);
    const impact = await firstValueFrom(this.api.deleteImpact(p.id)).catch(() => ({ openLeads: 0, upcomingVisits: 0 }));
    const extra = [impact.upcomingVisits ? `${impact.upcomingVisits} scheduled site visit(s) will be cancelled.` : '', impact.openLeads ? `${impact.openLeads} open lead(s) keep their history but lose the live listing.` : ''].filter(Boolean).join(' ');
    const ok = await this.confirm.confirm({ title: 'Delete property?', message: `${p.propertyCode} · ${p.title} will be removed from the website, the property list and the dashboard counts. ${extra}`.trim(), confirmText: 'Delete property', danger: true });
    if (!ok) return;
    this.api.delete(p.id).subscribe({
      next: r => this.notify.success(r.cancelledVisits ? `Property deleted · ${r.cancelledVisits} visit(s) cancelled` : 'Property deleted'),
      error: e => this.notify.error(problemMessage(e) ?? 'Delete failed')
    });
  }

  open(p: PropertyCard): void { this.router.navigate(['/admin/properties', p.id]); }
}
