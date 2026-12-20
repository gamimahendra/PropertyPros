import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, of } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { PropertyCardComponent } from '../../../shared/components/property-card.component';
import { EmptyStateComponent, LoadingStateComponent } from '../../../shared/components/ui.components';
import { EnquiryDialogService } from '../../../shared/components/enquiry-dialog.service';
import { PublicApi } from '../../../core/services/data.services';
import { NotifyService, SeoService } from '../../../core/services/ui.services';
import { PropertyCard, PropertyPurpose, PropertySearchQuery, PropertyType } from '../../../core/models/models';
import { PROPERTY_TYPE_LABELS } from '../../../core/utils/format';
import { BudgetOption, RENT_BUDGETS, SALE_BUDGETS, queryToParams } from '../../../core/utils/search-params';

type Goal = 'self' | 'investment' | 'rental';

/** Guided 6-step finder: Buy/Rent → Location → Budget → Type → BHK → Purpose → matching properties. */
@Component({
  selector: 'app-property-finder',
  imports: [RouterLink, IconComponent, PropertyCardComponent, EmptyStateComponent, LoadingStateComponent],
  templateUrl: './property-finder.component.html',
  styleUrl: './property-finder.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PropertyFinderComponent {
  private readonly api = inject(PublicApi);
  private readonly notify = inject(NotifyService);
  readonly dialog = inject(EnquiryDialogService);

  readonly steps = ['Buy or Rent', 'Location', 'Budget', 'Property Type', 'BHK', 'Purpose'];
  readonly step = signal(0);
  readonly purpose = signal<PropertyPurpose | null>(null);
  readonly localityIds = signal<number[]>([]);
  readonly budgetId = signal<string | null>(null);
  readonly types = signal<PropertyType[]>([]);
  readonly bhk = signal<number[]>([]);
  readonly goal = signal<Goal | null>(null);

  readonly results = signal<{ status: 'idle' | 'loading' | 'ready' | 'error'; items: PropertyCard[]; total: number }>({ status: 'idle', items: [], total: 0 });
  readonly lookups = toSignal(this.api.lookups().pipe(catchError(() => of(null))), { initialValue: null });
  readonly budgets = computed<BudgetOption[]>(() => (this.purpose() === 'Rent' ? RENT_BUDGETS : SALE_BUDGETS));
  readonly typeOptions: { id: PropertyType; label: string; icon: string }[] = [
    { id: 'Apartment', label: PROPERTY_TYPE_LABELS.Apartment, icon: 'building' }, { id: 'Villa', label: PROPERTY_TYPE_LABELS.Villa, icon: 'home' },
    { id: 'IndependentHouse', label: PROPERTY_TYPE_LABELS.IndependentHouse, icon: 'home' }, { id: 'Penthouse', label: PROPERTY_TYPE_LABELS.Penthouse, icon: 'star' },
    { id: 'Plot', label: PROPERTY_TYPE_LABELS.Plot, icon: 'map' }, { id: 'Office', label: PROPERTY_TYPE_LABELS.Office, icon: 'briefcase' },
    { id: 'Shop', label: PROPERTY_TYPE_LABELS.Shop, icon: 'tag' },
  ];
  readonly goals: { id: Goal; label: string; text: string; icon: string }[] = [
    { id: 'self', label: 'Self use', text: 'A home or office for me / my family', icon: 'home' },
    { id: 'investment', label: 'Investment', text: 'Capital appreciation over time', icon: 'trending-up' },
    { id: 'rental', label: 'Rental income', text: 'Steady monthly returns', icon: 'rupee' },
  ];
  readonly canNext = computed(() => [this.purpose() !== null, true, this.budgetId() !== null, true, true, this.goal() !== null][this.step()]);
  readonly progress = computed(() => Math.round(((this.step() + (this.results().status === 'idle' ? 0 : 1)) / this.steps.length) * 100));
  readonly finalQuery = computed<PropertySearchQuery>(() => {
    const b = this.budgets().find(x => x.id === this.budgetId());
    return {
      purpose: this.purpose(), localityIds: this.localityIds(), types: this.types(), bhk: this.bhk(),
      minPrice: b?.min ?? null, maxPrice: b?.max ?? null,
      sort: this.goal() === 'investment' ? 'price_asc' : this.goal() === 'rental' ? 'popular' : 'featured'
    };
  });
  readonly queryParams = computed(() => queryToParams(this.finalQuery()));

  constructor() {
    inject(SeoService).set({ title: 'Smart Property Finder', description: 'Answer six quick questions and get a shortlist of verified properties that match your needs.', url: '/property-finder' });
  }

  toggleLocality(id: number): void { this.localityIds.update(l => (l.includes(id) ? l.filter(x => x !== id) : [...l, id])); }
  toggleType(t: PropertyType): void { this.types.update(l => (l.includes(t) ? l.filter(x => x !== t) : [...l, t])); }
  toggleBhk(b: number): void { this.bhk.update(l => (l.includes(b) ? l.filter(x => x !== b) : [...l, b])); }
  choosePurpose(p: PropertyPurpose): void { this.purpose.set(p); this.budgetId.set(null); this.next(); }

  next(): void {
    if (this.step() < this.steps.length - 1) this.step.update(s => s + 1);
    else this.find();
  }
  back(): void {
    if (this.results().status !== 'idle') { this.results.set({ status: 'idle', items: [], total: 0 }); return; }
    this.step.update(s => Math.max(0, s - 1));
  }
  restart(): void {
    this.step.set(0); this.purpose.set(null); this.localityIds.set([]); this.budgetId.set(null); this.types.set([]); this.bhk.set([]); this.goal.set(null);
    this.results.set({ status: 'idle', items: [], total: 0 });
  }

  find(): void {
    this.results.set({ status: 'loading', items: [], total: 0 });
    this.api.search({ ...this.finalQuery(), pageSize: 12 }).subscribe({
      next: r => this.results.set({ status: 'ready', items: r.items, total: r.totalCount }),
      error: () => this.results.set({ status: 'error', items: [], total: 0 })
    });
  }

  requestHelp(): void {
    const lk = this.lookups();
    const locs = this.localityIds().map(id => lk?.localities.find(l => l.id === id)?.name).filter(Boolean).join(', ');
    this.dialog.open('callback');
    this.notify.info(`Tell us your number — we'll call with options${locs ? ' in ' + locs : ''}.`);
  }
}
