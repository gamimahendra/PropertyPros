import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { IconComponent } from './icon.component';
import { FurnishingType, PossessionStatus, PropertySearchQuery, PropertyType, PublicLookups } from '../../core/models/models';
import { FURNISHING_LABELS, POSSESSION_LABELS, PROPERTY_TYPE_LABELS, formatPrice } from '../../core/utils/format';

/** Filter rail for property search (desktop sidebar and mobile filter drawer). */
@Component({
  selector: 'app-property-filter',
  imports: [IconComponent],
  templateUrl: './property-filter.component.html',
  styleUrl: './property-filter.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PropertyFilterComponent {
  readonly query = input.required<PropertySearchQuery>();
  readonly lookups = input<PublicLookups | null>(null);
  readonly changed = output<Partial<PropertySearchQuery>>();
  readonly cleared = output<void>();

  readonly showAllLocations = signal(false);
  readonly showAllAmenities = signal(false);

  readonly typeLabels = PROPERTY_TYPE_LABELS;
  readonly furnishingOptions = Object.entries(FURNISHING_LABELS) as [FurnishingType, string][];
  readonly possessionOptions = Object.entries(POSSESSION_LABELS) as [PossessionStatus, string][];
  readonly bhkOptions = [1, 2, 3, 4];
  readonly areaOptions = [
    { id: 'any', name: 'Any size', min: null, max: null },
    ...[500, 800, 1000, 1200, 1500, 2000, 3000].map(a => ({ id: String(a), name: `${a.toLocaleString('en-IN')}+ sq.ft`, min: a as number | null, max: null }))
  ];

  readonly isRent = computed(() => this.query().purpose === 'Rent');
  /** Budget steps (₹) — sale in Lakh/Crore, rent per month. */
  readonly budgetSteps = computed(() => this.isRent()
    ? [5000, 10000, 15000, 20000, 30000, 50000, 75000, 100000, 150000, 200000]
    : [1000000, 2500000, 4000000, 5000000, 7500000, 10000000, 15000000, 20000000, 30000000, 50000000]);
  readonly budgetLabel = computed(() => {
    const q = this.query();
    if (!q.minPrice && !q.maxPrice) return 'Any';
    return `${q.minPrice ? formatPrice(q.minPrice) : 'Any'} – ${q.maxPrice ? formatPrice(q.maxPrice) : 'Any'}`;
  });
  fmtBudget(v: number): string { return formatPrice(v, { perMonth: false }); }

  readonly typeList = computed(() => {
    const counts = new Map((this.lookups()?.typeCounts ?? []).map(t => [t.key, t.value]));
    return (Object.keys(PROPERTY_TYPE_LABELS) as PropertyType[]).map(t => ({ id: t, name: PROPERTY_TYPE_LABELS[t], count: counts.get(t) ?? 0 }));
  });
  readonly localityList = computed(() => {
    const list = this.lookups()?.localities ?? [];
    return this.showAllLocations() ? list : list.slice(0, 6);
  });
  readonly amenityList = computed(() => {
    const list = this.lookups()?.amenities ?? [];
    return this.showAllAmenities() ? list : list.slice(0, 6);
  });
  readonly areaValue = computed(() => {
    const q = this.query();
    return this.areaOptions.find(o => o.min === (q.minArea ?? null) && o.max === (q.maxArea ?? null))?.id ?? 'any';
  });
  readonly activeCount = computed(() => {
    const q = this.query();
    return (q.types?.length ?? 0) + (q.localityIds?.length ?? 0) + (q.bhk?.length ?? 0) + (q.amenityIds?.length ?? 0) + (q.furnishing?.length ?? 0) +
      (q.minPrice || q.maxPrice ? 1 : 0) + (q.minArea || q.maxArea ? 1 : 0) + (q.category ? 1 : 0) + (q.possession ? 1 : 0) + (q.verified ? 1 : 0);
  });

  has<T>(list: T[] | undefined, v: T): boolean { return !!list?.includes(v); }

  toggle<K extends 'types' | 'localityIds' | 'bhk' | 'amenityIds' | 'furnishing'>(key: K, value: NonNullable<PropertySearchQuery[K]>[number]): void {
    const current = (this.query()[key] ?? []) as unknown[];
    const next = current.includes(value) ? current.filter(v => v !== value) : [...current, value];
    this.changed.emit({ [key]: next } as Partial<PropertySearchQuery>);
  }

  setBudget(which: 'min' | 'max', raw: string): void {
    const v = raw ? Number(raw) : null;
    const q = this.query();
    let min = which === 'min' ? v : q.minPrice ?? null;
    let max = which === 'max' ? v : q.maxPrice ?? null;
    if (min !== null && max !== null && min > max) [min, max] = [max, min];
    this.changed.emit({ minPrice: min, maxPrice: max });
  }

  setArea(id: string): void {
    const o = this.areaOptions.find(a => a.id === id) ?? this.areaOptions[0]!;
    this.changed.emit({ minArea: o.min, maxArea: o.max });
  }

  setPossession(p: PossessionStatus | null): void {
    this.changed.emit({ possession: this.query().possession === p ? null : p });
  }

  setPurpose(p: 'Sale' | 'Rent' | null): void {
    this.changed.emit({ purpose: p, category: null, minPrice: null, maxPrice: null });
  }

  /** Commercial = offices, shops and warehouses for sale or lease. */
  setCommercial(): void {
    this.changed.emit({ purpose: null, category: 'commercial', types: [], bhk: [], minPrice: null, maxPrice: null });
  }

  toggleVerified(): void { this.changed.emit({ verified: this.query().verified ? null : true }); }
}
