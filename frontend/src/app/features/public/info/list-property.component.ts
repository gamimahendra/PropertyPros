import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import { FieldErrorComponent } from '../../../shared/components/overlays.component';
import { AppValidators, applyServerErrors } from '../../../core/utils/validators';
import { fieldErrors } from '../../../core/utils/errors';
import { catchError, map, of } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { PublicApi } from '../../../core/services/data.services';
import { NotifyService, SeoService } from '../../../core/services/ui.services';
import { problemMessage } from '../../../core/utils/errors';
import { PROPERTY_TYPE_LABELS, formatPrice, options } from '../../../core/utils/format';
import { PropertyPurpose, PropertyType } from '../../../core/models/models';

@Component({
  selector: 'app-list-property',
  imports: [RouterLink, ReactiveFormsModule, FieldErrorComponent, IconComponent],
  template: `
    <section class="page-hero">
      <div class="container">
        <nav class="crumbs"><a routerLink="/">Home</a><app-icon name="chevron-right" [size]="12" /><span>List Your Property</span></nav>
        <h1>List Your Property</h1>
        <p>Sell or rent out faster with verified buyers and tenants, free valuation and professional marketing.</p>
      </div>
    </section>
    <div class="container sec">
      <div class="lp">
        <div class="card form-card">
          @if (done()) {
            <div class="success-box"><div class="ic"><app-icon name="check" [size]="30" /></div><h3>Thank you, {{ form.controls.name.value }}!</h3><p class="muted">{{ done() }}</p>
              <p class="text-sm">Reference: <strong>{{ ref() }}</strong></p><a routerLink="/" class="btn btn--primary btn--sm">Back to Home</a></div>
          } @else {
            <h2 style="margin-bottom:18px">Property details</h2>
            <form [formGroup]="form" (ngSubmit)="submit()" id="lp-form" novalidate>
              <div class="form-grid">
                <div class="field"><span class="label required" id="lp-purpose">I want to</span>
                  <div class="segmented" style="width:100%" role="radiogroup" aria-labelledby="lp-purpose">
                    <button type="button" role="radio" style="flex:1;justify-content:center" [attr.aria-checked]="purpose() === 'Sale'" [class.is-active]="purpose() === 'Sale'" (click)="form.controls.purpose.setValue('Sale')">Sell</button>
                    <button type="button" role="radio" style="flex:1;justify-content:center" [attr.aria-checked]="purpose() === 'Rent'" [class.is-active]="purpose() === 'Rent'" (click)="form.controls.purpose.setValue('Rent')">Rent out</button>
                  </div></div>
                <div class="field"><label class="required" for="lp-type">Property type</label>
                  <select id="lp-type" class="select" formControlName="propertyType">
                    @for (t of types; track t.id) { <option [value]="t.id">{{ t.name }}</option> }
                  </select></div>
                <div class="field"><label class="required" for="lp-loc">Location / Society</label>
                  <input id="lp-loc" class="input" formControlName="location" list="lp-localities" placeholder="e.g. Bopal, Shivalik Sharda Harmony" />
                  <datalist id="lp-localities">@for (l of localities(); track l) { <option [value]="l"></option> }</datalist>
                  <app-field-error [control]="form.controls.location" label="Location" /></div>
                <div class="field"><label for="lp-bhk">BHK</label>
                  <select id="lp-bhk" class="select" formControlName="bhk">
                    <option [ngValue]="null">Select</option>
                    @for (b of [1, 2, 3, 4, 5]; track b) { <option [ngValue]="b">{{ b }} BHK</option> }
                  </select></div>
                <div class="field"><label for="lp-area">Area (sq.ft)</label>
                  <input id="lp-area" class="input" type="number" inputmode="numeric" formControlName="areaSqFt" placeholder="e.g. 1250" />
                  <app-field-error [control]="form.controls.areaSqFt" label="Area" /></div>
                <div class="field"><label for="lp-price">Expected {{ purpose() === 'Rent' ? 'rent / month' : 'price' }}</label>
                  <div class="input-group"><span class="addon">₹</span><input id="lp-price" class="input" type="number" inputmode="numeric" formControlName="expectedPrice" placeholder="e.g. 5500000" /></div>
                  @if (form.controls.expectedPrice.value) { <span class="hint">{{ priceText() }}</span> }
                  <app-field-error [control]="form.controls.expectedPrice" label="Price" /></div>
                <div class="field span-2"><label for="lp-details">Additional details</label>
                  <textarea id="lp-details" class="textarea" formControlName="details" rows="3" placeholder="Floor, furnishing, parking, possession date…" maxlength="1000"></textarea></div>
              </div>
              <h2 style="margin:26px 0 18px">Your contact</h2>
              <div class="form-grid">
                <div class="field"><label class="required" for="lp-name">Full name</label>
                  <input id="lp-name" class="input" formControlName="name" autocomplete="name" />
                  <app-field-error [control]="form.controls.name" label="Name" /></div>
                <div class="field"><label class="required" for="lp-phone">Mobile number</label>
                  <input id="lp-phone" class="input" type="tel" formControlName="phone" placeholder="+91 98765 43210" autocomplete="tel" />
                  <app-field-error [control]="form.controls.phone" label="Mobile number" /></div>
                <div class="field span-2"><label for="lp-email">Email</label>
                  <input id="lp-email" class="input" type="email" formControlName="email" autocomplete="email" />
                  <app-field-error [control]="form.controls.email" label="Email" /></div>
              </div>
            </form>
            @if (error()) { <p class="form-alert mt-2"><app-icon name="alert" [size]="15" /> {{ error() }}</p> }
            <div class="row mt-3" style="gap:12px;flex-wrap:wrap;align-items:center">
              <button type="submit" form="lp-form" class="btn btn--accent btn--lg" [disabled]="busy()">{{ busy() ? 'Submitting…' : 'Submit Property' }}</button>
            </div>
          }
        </div>
        <div class="stack">
          @for (b of benefits; track b.title) {
            <div class="card feature"><span class="feature__icon"><app-icon [name]="b.icon" [size]="20" /></span><h3 style="font-size:1rem">{{ b.title }}</h3><p>{{ b.text }}</p></div>
          }
        </div>
      </div>
    </div>`,
  styleUrl: './info-pages.scss',
  styles: [`.lp{display:grid;grid-template-columns:1.5fr 1fr;gap:24px;align-items:start}@media (max-width:900px){.lp{grid-template-columns:1fr}}
    .err-box{display:flex;gap:8px;align-items:center;color:var(--pp-red-600);background:var(--pp-red-50);padding:10px 12px;border-radius:8px;margin:16px 0 0;font-size:var(--pp-text-sm)}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ListPropertyComponent {
  private readonly api = inject(PublicApi);
  private readonly notify = inject(NotifyService);
  private readonly fb = inject(FormBuilder);
  private readonly qp = inject(ActivatedRoute).snapshot.queryParamMap;
  readonly types = options(PROPERTY_TYPE_LABELS);
  readonly localities = toSignal(this.api.lookups().pipe(map(l => l.localities.map(x => x.name)), catchError(() => of([] as string[]))), { initialValue: [] as string[] });
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly done = signal<string | null>(null);
  readonly ref = signal('');
  readonly form = this.fb.nonNullable.group({
    purpose: [(this.qp.get('purpose') === 'Rent' ? 'Rent' : 'Sale') as PropertyPurpose],
    propertyType: [((this.qp.get('type') as PropertyType | null) ?? 'Apartment') as PropertyType, Validators.required],
    location: [this.qp.get('location') ?? '', [Validators.required, Validators.minLength(2)]],
    bhk: this.fb.control<number | null>(null),
    areaSqFt: this.fb.control<number | null>(null, [Validators.min(100), Validators.max(1000000)]),
    expectedPrice: this.fb.control<number | null>(null, [Validators.min(1000)]),
    details: [''],
    name: ['', [Validators.required, Validators.minLength(2)]],
    phone: ['', [Validators.required, AppValidators.phone]],
    email: ['', AppValidators.email]
  });
  readonly purpose = toSignal(this.form.controls.purpose.valueChanges, { initialValue: this.form.controls.purpose.value });
  priceText(): string { return formatPrice(this.form.controls.expectedPrice.value, { perMonth: this.purpose() === 'Rent' }); }
  readonly benefits = [
    { icon: 'rupee', title: 'Free valuation', text: 'Get a realistic price based on recent deals in your society.' },
    { icon: 'camera', title: 'Professional photos', text: 'We shoot photos and a video walkthrough at no cost.' },
    { icon: 'shield-check', title: 'Verified buyers only', text: 'Every enquiry is screened before a site visit is scheduled.' },
    { icon: 'file-text', title: 'Paperwork handled', text: 'Agreements, token receipts and registration support.' },
  ];

  constructor() {
    inject(SeoService).set({ title: 'List Your Property — Sell or Rent Out', description: 'List your apartment, villa, plot or commercial space with PropertyPro. Free valuation and verified buyers.', url: '/list-property' });
  }

  submit(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    this.busy.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    this.api.listProperty({ ...v, propertyType: PROPERTY_TYPE_LABELS[v.propertyType], locality: v.location, email: v.email || null }).subscribe({
      next: r => { this.busy.set(false); this.ref.set(r.reference); this.done.set(r.message); this.notify.success('Property submitted'); },
      error: e => { this.busy.set(false); applyServerErrors(this.form, fieldErrors(e)); this.error.set(problemMessage(e) ?? 'Could not submit. Please try again.'); }
    });
  }
}
