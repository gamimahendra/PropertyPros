import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DatePipe } from '@angular/common';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { PropertyGalleryComponent } from '../../../shared/components/property-gallery.component';
import { EmiCalculatorComponent } from '../../../shared/components/emi-calculator.component';
import { AgentCardComponent } from '../../../shared/components/agent-card.component';
import { PropertyCardComponent, ImgFallbackDirective } from '../../../shared/components/property-card.component';
import { MapViewComponent } from '../../../shared/components/map-view.component';
import { EmptyStateComponent, ErrorStateComponent, LoadingStateComponent } from '../../../shared/components/ui.components';
import { EnquiryDialogService } from '../../../shared/components/enquiry-dialog.service';
import { PublicApi } from '../../../core/services/data.services';
import { CompareService, FavouritesService, NotifyService, SeoService } from '../../../core/services/ui.services';
import { NearbyCategory, PropertyCard, PropertyDetail } from '../../../core/models/models';
import {
  FURNISHING_LABELS, NEARBY_LABELS, POSSESSION_LABELS, PROPERTY_STATUS_LABELS, PROPERTY_TYPE_LABELS, formatArea, formatPrice,
  imageUrl, listingPrice, propertyBadge, telLink, whatsappLink
} from '../../../core/utils/format';
import { COMPANY } from '../../../core/config/company';
import { isNotFound } from '../../../core/utils/errors';
import { SearchMemoryService } from '../../../core/services/ui.services';
import { PropertyEnquiryComponent } from '../../../shared/components/property-enquiry.component';
import { environment } from '../../../../environments/environment';

type LoadState = { status: 'loading' } | { status: 'error'; notFound: boolean } | { status: 'ready'; p: PropertyDetail };

@Component({
  selector: 'app-property-details',
  imports: [RouterLink, IconComponent, PropertyGalleryComponent, EmiCalculatorComponent, AgentCardComponent, PropertyCardComponent, MapViewComponent,
    EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, ImgFallbackDirective, PropertyEnquiryComponent, DatePipe],
  templateUrl: './property-details.component.html',
  styleUrl: './property-details.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PropertyDetailsComponent {
  private readonly api = inject(PublicApi);
  private readonly seo = inject(SeoService);
  private readonly notify = inject(NotifyService);
  private readonly sanitizer = inject(DomSanitizer);
  readonly favourites = inject(FavouritesService);
  readonly compare = inject(CompareService);
  readonly dialog = inject(EnquiryDialogService);
  /** Filters of the last search, so 'Back to results' returns to the same list. */
  readonly backParams = inject(SearchMemoryService).params;

  /** Route params (component input binding): /properties/:id, or the legacy /property/:slug alias. */
  readonly id = input<string | undefined>();
  readonly slug = input<string | undefined>();
  private readonly key = computed(() => this.id() ?? this.slug() ?? '');
  readonly retry = signal(0);

  readonly state = toSignal(
    toObservable(computed(() => ({ key: this.key(), r: this.retry() }))).pipe(
      switchMap(({ key }) => this.api.property(key).pipe(
        map(p => ({ status: 'ready', p }) as LoadState),
        catchError((e: unknown) => of({ status: 'error', notFound: isNotFound(e) } as LoadState)),
        startWith({ status: 'loading' } as LoadState)))
    ),
    { initialValue: { status: 'loading' } as LoadState }
  );
  readonly property = computed(() => { const s = this.state(); return s.status === 'ready' ? s.p : null; });

  readonly similar = toSignal(
    toObservable(computed(() => this.property()?.id ?? null)).pipe(
      switchMap(id => (id ? this.api.similar(id, 4).pipe(catchError(() => of([] as PropertyCard[]))) : of(null)))
    ), { initialValue: null }
  );

  readonly activeSection = signal('overview');
  readonly nearbyFilter = signal<NearbyCategory | null>(null);
  readonly showVideo = signal(false);

  readonly sections = [
    { id: 'overview', label: 'Overview' }, { id: 'amenities', label: 'Amenities' }, { id: 'location', label: 'Location' },
    { id: 'floor-plan', label: 'Floor Plan' }, { id: 'video', label: 'Video' }, { id: 'enquiries', label: 'Enquiries' },
  ];
  readonly nearbyCats: NearbyCategory[] = ['School', 'Hospital', 'Metro', 'Mall'];
  readonly nearbyLabels = NEARBY_LABELS;

  readonly images = computed(() => this.property()?.media.filter(m => m.mediaType === 'Image') ?? []);
  readonly floorPlans = computed(() => this.property()?.media.filter(m => m.mediaType === 'FloorPlan') ?? []);
  readonly uploadedVideo = computed(() => this.property()?.media.find(m => m.mediaType === 'Video') ?? null);
  readonly badge = computed(() => { const p = this.property(); return p ? propertyBadge({ ...p, isProject: p.isProject }) : null; });
  readonly price = computed(() => { const p = this.property(); return p ? listingPrice(p) : ''; });
  readonly pricePerSqft = computed(() => {
    const p = this.property();
    return p && p.purpose === 'Sale' && p.areaSqFt ? `₹ ${Math.round(p.price / p.areaSqFt).toLocaleString('en-IN')} / sq.ft` : null;
  });
  readonly statusLabels = PROPERTY_STATUS_LABELS;
  /** Visits can be requested for Available and Under Offer listings. */
  readonly canVisit = computed(() => { const s = this.property()?.status; return s === 'Available' || s === 'UnderOffer'; });
  readonly isFav = computed(() => { const p = this.property(); return !!p && this.favourites.ids().includes(p.id); });
  readonly inCompare = computed(() => { const p = this.property(); return !!p && this.compare.items().some(i => i.id === p.id); });
  readonly nearby = computed(() => {
    const list = this.property()?.nearbyPlaces ?? [];
    const f = this.nearbyFilter();
    return f ? list.filter(n => n.category === f) : list;
  });
  readonly homePoint = computed<[number, number] | null>(() => { const p = this.property(); return p ? [p.latitude, p.longitude] : null; });

  readonly facts = computed(() => {
    const p = this.property();
    if (!p) return [];
    return [
      p.bhk ? { icon: 'bed', value: String(p.bhk), label: 'Bedrooms' } : { icon: 'building', value: PROPERTY_TYPE_LABELS[p.propertyType], label: 'Type' },
      p.bathrooms ? { icon: 'bath', value: String(p.bathrooms), label: 'Bathrooms' } : null,
      (() => { const [value, ...unit] = formatArea(p.areaSqFt).split(' '); return { icon: 'area', value: value!, label: unit.join(' ') }; })(),
      p.floor !== null && p.floor !== undefined ? { icon: 'layers', value: p.floor === 0 ? 'Ground' : ordinal(p.floor), label: p.totalFloors ? `of ${p.totalFloors} Floors` : 'Floor' } : null,
      p.parking ? { icon: 'car', value: String(p.parking), label: 'Parking' } : null,
    ].filter((x): x is { icon: string; value: string; label: string } => !!x);
  });

  readonly details = computed(() => {
    const p = this.property();
    if (!p) return [];
    const rows: [string, string | null][] = [
      ['Property ID', p.propertyCode], ['Listed on', new Date(p.publishedDate ?? p.createdDate).toLocaleDateString('en-IN', { dateStyle: 'medium' })], ['Type', PROPERTY_TYPE_LABELS[p.propertyType]], ['Purpose', p.purpose === 'Rent' ? 'For Rent' : 'For Sale'],
      ['BHK', p.bhk ? String(p.bhk) : null], ['Built-up Area', formatArea(p.areaSqFt)], ['Carpet Area', p.carpetAreaSqFt ? formatArea(p.carpetAreaSqFt) : null],
      ['Bathrooms', p.bathrooms?.toString() ?? null], ['Balconies', p.balconies?.toString() ?? null],
      ['Floor', p.floor !== null ? `${p.floor === 0 ? 'Ground' : p.floor} of ${p.totalFloors ?? '—'}` : null],
      ['Furnishing', p.furnishing ? FURNISHING_LABELS[p.furnishing] : null], ['Parking', p.parking?.toString() ?? null],
      ['Possession', POSSESSION_LABELS[p.possession] + (p.possessionDate ? ` · ${new Date(p.possessionDate).toLocaleDateString('en-IN', { month: 'short', year: 'numeric' })}` : '')],
      ['Age', p.yearBuilt ? `${Math.max(0, new Date().getFullYear() - p.yearBuilt)} Years` : null], ['Facing', p.facing],
      ['Maintenance', p.maintenanceCharges ? `${formatPrice(p.maintenanceCharges)} / month` : null],
      ['Project', p.projectName], ['Developer', p.developerName], ['RERA No.', p.reraNumber],
    ];
    return rows.filter(r => r[1]).map(r => ({ label: r[0], value: r[1]! }));
  });

  readonly highlights = computed(() => {
    const p = this.property();
    if (!p) return [];
    return [
      p.isVerified ? 'Verified listing — documents checked' : null,
      p.possession === 'ReadyToMove' ? 'Ready to move' : 'Under construction · flexible payment plan',
      p.furnishing === 'FullyFurnished' ? 'Fully furnished' : p.furnishing === 'SemiFurnished' ? 'Semi furnished' : null,
      p.priceNegotiable ? 'Price negotiable' : null,
      p.facing ? `${p.facing} facing` : null,
      p.nearbyPlaces.find(n => n.category === 'Metro') ? `Metro within ${p.nearbyPlaces.find(n => n.category === 'Metro')!.distanceKm} km` : null,
    ].filter((x): x is string => !!x);
  });

  readonly videoEmbed = computed<SafeResourceUrl | null>(() => {
    const url = this.property()?.videoUrl;
    if (!url) return null;
    const yt = url.match(/(?:youtube\.com\/watch\?v=|youtu\.be\/|youtube\.com\/embed\/)([\w-]{11})/);
    if (yt) return this.sanitizer.bypassSecurityTrustResourceUrl(`https://www.youtube-nocookie.com/embed/${yt[1]}`);
    return null;
  });
  readonly videoFile = computed(() => {
    const p = this.property();
    if (!p) return null;
    if (this.uploadedVideo()) return imageUrl(this.uploadedVideo()!.url);
    return p.videoUrl && !this.videoEmbed() && /\.(mp4|webm)(\?|$)/i.test(p.videoUrl) ? p.videoUrl : null;
  });

  readonly whatsapp = computed(() => {
    const p = this.property();
    if (!p) return '#';
    return whatsappLink(p.agent?.whatsApp ?? p.agent?.phone ?? COMPANY.whatsapp,
      `Hi, I'm interested in "${p.title}" (${p.propertyCode}) in ${p.locality} listed at ${listingPrice(p)}. Is it available?`);
  });
  readonly tel = computed(() => telLink(this.property()?.agent?.phone ?? COMPANY.phone));

  constructor() {
    effect(() => {
      const s = this.state();
      if (s.status === 'error') untracked(() => this.seo.set({ title: s.notFound ? 'Property not found' : 'Property unavailable', noIndex: true }));
    });
    effect(() => {
      const p = this.property();
      if (!p) return;
      untracked(() => {
        const cover = this.images()[0]?.url ?? null;
        this.seo.set({
          title: p.metaTitle || `${p.title} in ${p.locality}, ${p.city}`,
          description: p.metaDescription || `${p.title} ${p.purpose === 'Rent' ? 'for rent' : 'for sale'} in ${p.locality}, ${p.city}. ${formatArea(p.areaSqFt)}, ${listingPrice(p)}.`,
          url: `/properties/${p.id}`,
          image: cover ? imageUrl(cover, 1200) : null,
          type: 'product',
          jsonLd: {
            '@context': 'https://schema.org', '@type': 'RealEstateListing', name: p.title, url: `${environment.siteUrl}/properties/${p.id}`,
            description: p.description, image: this.images().map(i => imageUrl(i.url, 1200)), datePosted: p.publishedDate ?? p.createdDate,
            offers: { '@type': 'Offer', price: p.price, priceCurrency: 'INR', availability: p.status === 'Available' || p.status === 'UnderOffer' ? 'https://schema.org/InStock' : 'https://schema.org/SoldOut' },
            address: { '@type': 'PostalAddress', streetAddress: p.address, addressLocality: p.city, postalCode: p.pincode, addressRegion: 'Gujarat', addressCountry: 'IN' },
            geo: { '@type': 'GeoCoordinates', latitude: p.latitude, longitude: p.longitude }
          }
        });
      });
    });
  }

  goTo(id: string): void {
    this.activeSection.set(id);
    document.getElementById('sec-' + id)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  toggleFav(): void {
    const p = this.property();
    if (!p) return;
    this.notify.info(this.favourites.toggle(p.id) ? 'Saved to your favourites' : 'Removed from favourites');
  }

  toggleCompare(): void {
    const p = this.property();
    if (!p) return;
    const card = { id: p.id, title: p.title, coverImageUrl: this.images()[0]?.url ?? null, locality: p.locality };
    if (!this.compare.toggle(card)) this.notify.warning('You can compare up to 3 properties.');
  }

  async share(): Promise<void> {
    const p = this.property();
    if (!p) return;
    const url = `${location.origin}/properties/${p.id}`;
    try {
      if (navigator.share) { await navigator.share({ title: p.title, text: `${p.title} · ${listingPrice(p)}`, url }); return; }
      await navigator.clipboard.writeText(url);
      this.notify.success('Link copied to clipboard');
    } catch { /* user cancelled share */ }
  }

  playVideo(): void {
    if (this.videoEmbed() || this.videoFile()) {
      this.showVideo.set(true);
      this.goTo('video');
    } else {
      this.goTo('video');
    }
  }

  img(u: string, w = 1200): string { return imageUrl(u, w); }
}

function ordinal(n: number): string {
  const s = ['th', 'st', 'nd', 'rd'], v = n % 100;
  return n + (s[(v - 20) % 10] || s[v] || s[0])!;
}
