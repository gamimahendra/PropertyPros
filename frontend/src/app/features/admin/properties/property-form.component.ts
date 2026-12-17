import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import { IconComponent } from '../../../shared/components/icon.component';
import { ErrorStateComponent, LoadingStateComponent, PageHeaderComponent } from '../../../shared/components/ui.components';
import { FieldErrorComponent } from '../../../shared/components/overlays.component';
import { MapViewComponent } from '../../../shared/components/map-view.component';
import { ImgFallbackDirective } from '../../../shared/components/property-card.component';
import { readImageAsDataUrl } from '../../../shared/components/image-utils';
import { AdminApi, PropertyApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { ConfirmService, NotifyService, SeoService } from '../../../core/services/ui.services';
import { fieldErrors, problemMessage } from '../../../core/utils/errors';
import { applyServerErrors, toDateInput } from '../../../core/utils/validators';
import {
  AdminLookups, Amenity, FurnishingType, Media, PossessionStatus, PropertyDetail, PropertyPurpose, PropertyStatus, PropertyType, PropertyUpsert
} from '../../../core/models/models';
import {
  AREA_UNITS, AreaUnit, COMMERCIAL_TYPES, DISPLAY, PROPERTY_STATUS_LABELS, PROPERTY_TYPE_LABELS, PUBLIC_STATUSES, RESIDENTIAL_TYPES, formatPrice, fromSqFt, imageUrl, toSqFt
} from '../../../core/utils/format';
import { OPTS } from '../shared/admin-helpers';
import { environment } from '../../../../environments/environment';

const MAX_IMAGES = 12;
/** Listing purpose shown to the user. Buy / Rent are residential (plots can only be bought); Commercial covers offices, shops and warehouses for sale or lease. */
type Listing = 'Buy' | 'Rent' | 'Commercial';

@Component({
  selector: 'app-property-form',
  imports: [RouterLink, ReactiveFormsModule, IconComponent, PageHeaderComponent, LoadingStateComponent, ErrorStateComponent, FieldErrorComponent,
    MapViewComponent, ImgFallbackDirective],
  templateUrl: './property-form.component.html',
  styleUrl: './property-form.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PropertyFormComponent {
  private readonly api = inject(PropertyApi);
  private readonly admin = inject(AdminApi);
  private readonly router = inject(Router);
  private readonly notify = inject(NotifyService);
  private readonly confirm = inject(ConfirmService);
  private readonly fb = inject(FormBuilder);
  readonly auth = inject(AuthService);

  /** Route param (edit mode). */
  readonly id = input<string | undefined>();
  readonly propertyId = computed(() => (this.id() ? Number(this.id()) : null));
  readonly isEdit = computed(() => !!this.propertyId());

  readonly opts = OPTS;
  readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly lookups = signal<AdminLookups | null>(null);
  readonly detail = signal<PropertyDetail | null>(null);
  readonly media = signal<Media[]>([]);
  readonly uploading = signal(false);
  readonly dragIndex = signal<number | null>(null);
  readonly activeSection = signal('basic');
  private tempId = -1;
  /** True while the form is being filled from stored data (skip unit conversion). */
  private resetting = false;

  readonly form = this.fb.group({
    title: ['', [Validators.required, Validators.minLength(5), Validators.maxLength(150)]],
    propertyType: this.fb.nonNullable.control<PropertyType>('Apartment', Validators.required),
    purpose: this.fb.nonNullable.control<PropertyPurpose>('Sale', Validators.required),
    isProject: [false],
    projectName: [''],
    developerName: [''],
    reraNumber: [''],
    price: this.fb.control<number | null>(null, [Validators.required, Validators.min(1)]),
    maintenanceCharges: this.fb.control<number | null>(null, Validators.min(0)),
    priceNegotiable: [true],
    listing: this.fb.nonNullable.control<Listing>('Buy'),
    /** Unit the areas below are typed in (stored as sq.ft). */
    areaUnit: this.fb.nonNullable.control<AreaUnit>(DISPLAY.areaUnit),
    areaSqFt: this.fb.control<number | null>(null, [Validators.required, Validators.min(1), Validators.max(1_000_000)]),
    carpetAreaSqFt: this.fb.control<number | null>(null, Validators.min(0)),
    bhk: this.fb.control<number | null>(2),
    bathrooms: this.fb.control<number | null>(2, [Validators.min(0), Validators.max(20)]),
    balconies: this.fb.control<number | null>(1, [Validators.min(0), Validators.max(20)]),
    floor: this.fb.control<number | null>(null, [Validators.min(0), Validators.max(200)]),
    totalFloors: this.fb.control<number | null>(null, [Validators.min(0), Validators.max(200)]),
    parking: this.fb.control<number | null>(1, [Validators.min(0), Validators.max(50)]),
    furnishing: this.fb.control<FurnishingType | null>('SemiFurnished'),
    possession: this.fb.nonNullable.control<PossessionStatus>('ReadyToMove'),
    possessionDate: [''],
    yearBuilt: this.fb.control<number | null>(null, [Validators.min(1950), Validators.max(new Date().getFullYear() + 6)]),
    facing: [''],
    localityId: this.fb.control<number | null>(null, Validators.required),
    address: ['', [Validators.required, Validators.maxLength(250)]],
    city: ['Ahmedabad', Validators.required],
    pincode: ['', Validators.pattern(/^\d{6}$/)],
    latitude: this.fb.nonNullable.control(environment.map.defaultCenter[0]),
    longitude: this.fb.nonNullable.control(environment.map.defaultCenter[1]),
    description: ['', [Validators.required, Validators.minLength(30), Validators.maxLength(4000)]],
    videoUrl: ['', Validators.pattern(/^https:\/\/\S+$/)],
    metaTitle: ['', Validators.maxLength(70)],
    metaDescription: ['', Validators.maxLength(170)],
    agentId: this.fb.control<number | null>(null),
    status: this.fb.nonNullable.control<PropertyStatus>('Draft'),
    isVerified: [false],
    isFeatured: [false],
    amenityIds: this.fb.nonNullable.control<number[]>([])
  });

  private readonly value = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });
  readonly type = computed(() => this.value().propertyType ?? 'Apartment');
  readonly isResidential = computed(() => RESIDENTIAL_TYPES.includes(this.type() as PropertyType));
  readonly isPlot = computed(() => this.type() === 'Plot');
  readonly isRent = computed(() => this.value().purpose === 'Rent');
  readonly listing = computed(() => this.value().listing ?? 'Buy');
  readonly statusLabels = PROPERTY_STATUS_LABELS;
  readonly isPublic = computed(() => PUBLIC_STATUSES.includes(this.value().status ?? 'Draft'));
  readonly unit = computed(() => this.value().areaUnit ?? 'sqft');
  readonly unitLabel = computed(() => AREA_UNITS[this.unit()].label);
  readonly areaUnits = (Object.keys(AREA_UNITS) as AreaUnit[]).map(id => ({ id, name: AREA_UNITS[id].label }));
  /** Property types allowed for the chosen listing purpose. */
  readonly typeOptions = computed(() => typesFor(this.listing()).map(id => ({ id, name: PROPERTY_TYPE_LABELS[id] })));
  readonly priceLabel = computed(() => (this.listing() === 'Commercial' ? (this.isRent() ? 'Monthly lease rent' : 'Sale price') : this.isRent() ? 'Monthly rent' : 'Sale price'));
  readonly areaInSqFt = computed(() => { const a = this.value().areaSqFt; return a ? toSqFt(a, this.unit()) : null; });
  readonly pricePreview = computed(() => (this.value().price ? formatPrice(this.value().price!, { perMonth: this.isRent() }) : ''));
  readonly pricePerSqft = computed(() => { const v = this.value(); const a = this.areaInSqFt(); return v.price && a && !this.isRent() ? Math.round(v.price / a).toLocaleString('en-IN') : null; });
  readonly point = computed<[number, number]>(() => [this.value().latitude ?? 0, this.value().longitude ?? 0]);
  readonly images = computed(() => this.media().filter(m => m.mediaType === 'Image'));
  readonly floorPlans = computed(() => this.media().filter(m => m.mediaType === 'FloorPlan'));
  readonly amenityGroups = computed(() => {
    const groups = new Map<string, Amenity[]>();
    (this.lookups()?.amenities ?? []).forEach(a => groups.set(a.category, [...(groups.get(a.category) ?? []), a]));
    return [...groups.entries()].map(([name, items]) => ({ name, items }));
  });
  readonly selectedAmenities = computed(() => this.value().amenityIds ?? []);
  readonly seo = computed(() => {
    const v = this.value();
    const loc = this.lookups()?.localities.find(l => l.id === v.localityId)?.name ?? 'Ahmedabad';
    return {
      title: v.metaTitle || `${v.title || 'Property title'} in ${loc}`,
      desc: v.metaDescription || (v.description ?? '').slice(0, 160) || 'Description shown in search results…',
      url: `${environment.siteUrl.replace(/^https?:\/\//, '')}/properties/${this.detail()?.id ?? 'new'}`
    };
  });

  readonly sections = [
    { id: 'basic', label: 'Basic Information', icon: 'home' }, { id: 'price', label: 'Price & Area', icon: 'rupee' },
    { id: 'details', label: 'Specifications', icon: 'list-checks' }, { id: 'location', label: 'Location', icon: 'map-pin' },
    { id: 'amenities', label: 'Amenities', icon: 'sparkles' }, { id: 'media', label: 'Photos & Floor Plans', icon: 'image' },
    { id: 'description', label: 'Description & SEO', icon: 'file-text' }, { id: 'publish', label: 'Publishing', icon: 'globe' }
  ];

  constructor() {
    inject(SeoService).set({ title: 'Property', noIndex: true });
    // Keep purpose and property type consistent with the chosen listing purpose.
    this.form.controls.listing.valueChanges.subscribe(l => this.applyListing(l));
    // Typed areas follow the selected unit (converted, not just relabelled).
    let prevUnit = this.form.controls.areaUnit.value;
    this.form.controls.areaUnit.valueChanges.subscribe(u => {
      if (this.resetting) { prevUnit = u; return; }
      const conv = (v: number | null) => (v ? fromSqFt(toSqFt(v, prevUnit), u) : v);
      this.form.patchValue({ areaSqFt: conv(this.form.controls.areaSqFt.value), carpetAreaSqFt: conv(this.form.controls.carpetAreaSqFt.value) }, { emitEvent: true });
      prevUnit = u;
    });
    effect(() => {
      const id = this.propertyId();
      untracked(() => this.load(id));
    });
  }

  setListing(l: Listing): void { this.form.controls.listing.setValue(l); this.form.markAsDirty(); }

  private applyListing(l: Listing): void {
    if (this.resetting) return;
    const purpose = this.form.controls.purpose;
    if (l === 'Buy') purpose.setValue('Sale');
    if (l === 'Rent') purpose.setValue('Rent');
    const allowed = typesFor(l);
    const type = this.form.controls.propertyType;
    if (!allowed.includes(type.value)) type.setValue(allowed[0]!);
  }

  private listingOf(type: PropertyType, purpose: PropertyPurpose): Listing {
    return COMMERCIAL_TYPES.includes(type) ? 'Commercial' : purpose === 'Rent' ? 'Rent' : 'Buy';
  }

  load(id: number | null): void {
    this.status.set('loading');
    this.admin.lookups().subscribe({ next: l => this.lookups.set(l), error: () => this.status.set('error') });
    if (!id) {
      this.resetting = true;
      this.form.reset({ propertyType: 'Apartment', purpose: 'Sale', city: 'Ahmedabad', bathrooms: 2, balconies: 1, bhk: 2, parking: 1, furnishing: 'SemiFurnished',
        possession: 'ReadyToMove', priceNegotiable: true, status: 'Draft', listing: 'Buy', areaUnit: DISPLAY.areaUnit, latitude: environment.map.defaultCenter[0], longitude: environment.map.defaultCenter[1],
        agentId: this.auth.user()?.agentId ?? null, amenityIds: [] });
      this.resetting = false;
      this.media.set([]);
      this.status.set('ready');
      return;
    }
    this.api.get(id).subscribe({
      next: d => {
        this.detail.set(d);
        this.resetting = true;
        this.form.reset({
          ...d, possessionDate: toDateInput(d.possessionDate), facing: d.facing ?? '', projectName: d.projectName ?? '', developerName: d.developerName ?? '',
          reraNumber: d.reraNumber ?? '', pincode: d.pincode ?? '', videoUrl: d.videoUrl ?? '', metaTitle: d.metaTitle ?? '', metaDescription: d.metaDescription ?? '',
          amenityIds: d.amenities.map(a => a.id), listing: this.listingOf(d.propertyType, d.purpose), areaUnit: DISPLAY.areaUnit,
          areaSqFt: fromSqFt(d.areaSqFt, DISPLAY.areaUnit), carpetAreaSqFt: d.carpetAreaSqFt ? fromSqFt(d.carpetAreaSqFt, DISPLAY.areaUnit) : null
        });
        this.resetting = false;
        this.media.set(d.media);
        this.status.set('ready');
      },
      error: () => this.status.set('error')
    });
  }

  // ── Sections nav ──
  goTo(id: string): void {
    this.activeSection.set(id);
    document.getElementById('fs-' + id)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  // ── Location ──
  pick(latLng: [number, number]): void { this.form.patchValue({ latitude: latLng[0], longitude: latLng[1] }); }
  useLocalityCentre(): void {
    const id = this.form.controls.localityId.value;
    this.admin.localityDetails().subscribe(list => {
      const l = list.find(x => x.id === id);
      if (l) this.form.patchValue({ latitude: l.latitude, longitude: l.longitude, city: l.city });
    });
  }

  // ── Amenities ──
  hasAmenity(id: number): boolean { return this.selectedAmenities().includes(id); }
  toggleAmenity(id: number): void {
    const c = this.form.controls.amenityIds;
    c.setValue(c.value.includes(id) ? c.value.filter(x => x !== id) : [...c.value, id]);
    c.markAsDirty();
  }

  // ── Media: native file input + canvas resize; previews are data URLs ──
  async addFiles(e: Event, type: 'Image' | 'FloorPlan'): Promise<void> {
    const input = e.target as HTMLInputElement;
    const files = Array.from(input.files ?? []);
    input.value = '';
    if (!files.length) return;
    const room = type === 'Image' ? MAX_IMAGES - this.images().length : 4 - this.floorPlans().length;
    if (room <= 0) { this.notify.warning(type === 'Image' ? `Up to ${MAX_IMAGES} photos per listing.` : 'Up to 4 floor plans per listing.'); return; }
    this.uploading.set(true);
    const added: Media[] = [];
    for (const file of files.slice(0, room)) {
      try {
        const url = await readImageAsDataUrl(file, type === 'Image' ? 1280 : 1400, type === 'Image' ? 0.75 : 0.85);
        added.push({ id: this.tempId--, mediaType: type, url, caption: file.name.replace(/\.[^.]+$/, '').replace(/[-_]+/g, ' ').slice(0, 60), sortOrder: 999, isCover: false });
      } catch (err) {
        this.notify.error(err instanceof Error ? err.message : 'Could not read the file.');
      }
    }
    if (files.length > room) this.notify.warning(`Only ${room} more ${type === 'Image' ? 'photo(s)' : 'floor plan(s)'} could be added.`);
    this.media.update(m => {
      const next = [...m, ...added];
      if (type === 'Image' && !next.some(x => x.mediaType === 'Image' && x.isCover)) {
        const first = next.find(x => x.mediaType === 'Image');
        if (first) first.isCover = true;
      }
      return next;
    });
    this.uploading.set(false);
    this.form.markAsDirty();
  }

  setCover(m: Media): void {
    this.media.update(list => list.map(x => ({ ...x, isCover: x.mediaType === 'Image' && x.id === m.id })));
    this.form.markAsDirty();
  }

  caption(m: Media, value: string): void {
    this.media.update(list => list.map(x => (x.id === m.id ? { ...x, caption: value.slice(0, 80) || null } : x)));
    this.form.markAsDirty();
  }

  async removeMedia(m: Media): Promise<void> {
    if (!(await this.confirm.confirm({ title: 'Remove image?', message: 'The image will be removed when you save the property.', confirmText: 'Remove', danger: true }))) return;
    this.media.update(list => {
      const next = list.filter(x => x.id !== m.id);
      if (m.isCover) { const first = next.find(x => x.mediaType === 'Image'); if (first) first.isCover = true; }
      return next;
    });
    this.form.markAsDirty();
  }

  /** Reorder images (buttons for keyboard users, drag & drop for mouse). */
  move(index: number, delta: number): void {
    const imgs = [...this.images()];
    const target = index + delta;
    if (target < 0 || target >= imgs.length) return;
    [imgs[index], imgs[target]] = [imgs[target]!, imgs[index]!];
    this.media.set([...imgs, ...this.floorPlans()]);
    this.form.markAsDirty();
  }
  onDragStart(i: number): void { this.dragIndex.set(i); }
  onDrop(i: number): void {
    const from = this.dragIndex();
    this.dragIndex.set(null);
    if (from === null || from === i) return;
    const imgs = [...this.images()];
    const [item] = imgs.splice(from, 1);
    imgs.splice(i, 0, item!);
    this.media.set([...imgs, ...this.floorPlans()]);
    this.form.markAsDirty();
  }

  /** Replaces one photo / floor plan with a new file, keeping its position, caption and cover flag. */
  async replaceMedia(m: Media, e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    this.uploading.set(true);
    try {
      const url = await readImageAsDataUrl(file, m.mediaType === 'Image' ? 1280 : 1400, m.mediaType === 'Image' ? 0.75 : 0.85);
      this.media.update(list => list.map(x => (x.id === m.id ? { ...x, url } : x)));
      this.form.markAsDirty();
      this.notify.success('Image replaced — save the property to keep it');
    } catch (err) {
      this.notify.error(err instanceof Error ? err.message : 'Could not read the file.');
    } finally {
      this.uploading.set(false);
    }
  }

  img(u: string): string { return imageUrl(u, 400); }

  // ── Save ──
  private readonly submissionId = this.api.newSubmissionId();

  save(publish: boolean | null): void {
    if (publish === true && !PUBLIC_STATUSES.includes(this.form.controls.status.value)) this.form.controls.status.setValue('Available');
    if (publish === false) this.form.controls.status.setValue('Draft');
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.error.set('Please fix the highlighted fields before saving.');
      const first = Object.entries(this.form.controls).find(([, c]) => c.invalid)?.[0];
      const section = first ? this.sectionOf(first) : null;
      if (section) this.goTo(section);
      return;
    }
    if (PUBLIC_STATUSES.includes(this.form.controls.status.value) && !this.images().length) {
      this.error.set('Add at least one photo before publishing — or save as draft.');
      this.goTo('media');
      return;
    }
    const { listing: _l, areaUnit, ...v } = this.form.getRawValue();
    const dto: PropertyUpsert = {
      ...v, title: v.title!, areaSqFt: v.areaSqFt ? toSqFt(v.areaSqFt, areaUnit) : null,
      carpetAreaSqFt: v.carpetAreaSqFt ? toSqFt(v.carpetAreaSqFt, areaUnit) : null, address: v.address!, city: v.city!, description: v.description!, possessionDate: v.possessionDate || null,
      facing: v.facing || null, projectName: v.projectName || null, developerName: v.developerName || null, reraNumber: v.reraNumber || null,
      pincode: v.pincode || null, videoUrl: v.videoUrl || null, metaTitle: v.metaTitle || null, metaDescription: v.metaDescription || null,
      priceNegotiable: !!v.priceNegotiable, isProject: !!v.isProject, isVerified: !!v.isVerified, isFeatured: !!v.isFeatured, media: this.media()
    };
    this.saving.set(true);
    this.error.set(null);
    const id = this.propertyId();
    (id ? this.api.update(id, dto) : this.api.create(dto, this.submissionId)).subscribe({
      next: d => {
        this.saving.set(false);
        this.form.markAsPristine();
        this.notify.success(id ? 'Property updated' : `Property ${d.propertyCode} created`);
        this.router.navigate(['/admin/properties', d.id]);
      },
      error: e => {
        this.saving.set(false);
        const errs = fieldErrors(e);
        applyServerErrors(this.form, errs);
        this.error.set(problemMessage(e) ?? 'Could not save the property.');
        const section = Object.keys(errs).map(k => this.sectionOf(k)).find(Boolean);
        if (section) this.goTo(section);
      }
    });
  }

  private sectionOf(field: string): string | null {
    const map: Record<string, string> = {
      title: 'basic', propertyType: 'basic', purpose: 'basic', listing: 'basic', areaUnit: 'price', projectName: 'basic', price: 'price', maintenanceCharges: 'price', areaSqFt: 'price',
      carpetAreaSqFt: 'price', bhk: 'details', bathrooms: 'details', balconies: 'details', floor: 'details', totalFloors: 'details', parking: 'details',
      yearBuilt: 'details', localityId: 'location', address: 'location', city: 'location', pincode: 'location', description: 'description',
      videoUrl: 'description', metaTitle: 'description', metaDescription: 'description', media: 'media'
    };
    return map[field] ?? null;
  }

  async cancel(): Promise<void> {
    if (this.form.dirty && !(await this.confirm.confirm({ title: 'Discard changes?', message: 'You have unsaved changes on this property.', confirmText: 'Discard', danger: true }))) return;
    this.router.navigate(this.propertyId() ? ['/admin/properties', this.propertyId()] : ['/admin/properties']);
  }
}

function typesFor(l: Listing): PropertyType[] {
  return l === 'Commercial' ? COMMERCIAL_TYPES : l === 'Rent' ? RESIDENTIAL_TYPES : [...RESIDENTIAL_TYPES, 'Plot'];
}
