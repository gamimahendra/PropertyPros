import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ModalComponent, FieldErrorComponent } from '../../../shared/components/overlays.component';
import { IconComponent } from '../../../shared/components/icon.component';
import { AdminApi, CustomerApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { NotifyService } from '../../../core/services/ui.services';
import { CustomerDetail, CustomerType, LeadSource, LookupItem, PropertyType } from '../../../core/models/models';
import { fieldErrors, problemMessage } from '../../../core/utils/errors';
import { AppValidators, applyServerErrors } from '../../../core/utils/validators';
import { OPTS } from './admin-helpers';

@Component({
  selector: 'app-customer-form-dialog',
  imports: [ReactiveFormsModule, ModalComponent, FieldErrorComponent, IconComponent],
  template: `
    <app-modal [open]="visible()" [title]="editId() ? 'Edit Customer' : 'Add Customer'" width="700px" (closed)="visible.set(false)">
      <form [formGroup]="form" (ngSubmit)="save()" id="cust-form" novalidate>
        <div class="dlg-section">Contact</div>
        <div class="form-grid">
          <div class="field"><label class="required" for="cf-name">Full name</label><input id="cf-name" class="input" formControlName="fullName" />
            <app-field-error [control]="form.controls.fullName" label="Name" /></div>
          <div class="field"><label class="required" for="cf-type">Customer type</label>
            <select id="cf-type" class="select" formControlName="customerType">@for (o of opts.customerType; track o.id) { <option [ngValue]="o.id">{{ o.name }}</option> }</select></div>
          <div class="field"><label class="required" for="cf-phone">Phone</label><input id="cf-phone" class="input" type="tel" formControlName="phone" />
            <app-field-error [control]="form.controls.phone" label="Phone" /></div>
          <div class="field"><label for="cf-alt">Alternate phone</label><input id="cf-alt" class="input" type="tel" formControlName="alternatePhone" />
            <app-field-error [control]="form.controls.alternatePhone" label="Alternate phone" /></div>
          <div class="field"><label for="cf-email">Email</label><input id="cf-email" class="input" type="email" formControlName="email" />
            <app-field-error [control]="form.controls.email" label="Email" /></div>
          <div class="field"><label for="cf-city">City</label><input id="cf-city" class="input" formControlName="city" /></div>
        </div>
        <div class="dlg-section">Requirement</div>
        <div class="form-grid form-grid--3">
          <div class="field span-3"><label for="cf-req">Requirement</label><input id="cf-req" class="input" formControlName="requirement" placeholder="e.g. 3 BHK ready-to-move in Shela" /></div>
          <div class="field span-3"><span class="label" id="cf-ptype">Interested property types <span class="muted">(choose any)</span></span>
            <div class="choice-grid" role="group" aria-labelledby="cf-ptype">
              @for (o of opts.propertyType; track o.id) {
                <button type="button" class="choice" [attr.aria-pressed]="types().includes(o.id)" (click)="toggleType(o.id)">{{ o.name }}</button>
              }
            </div></div>
          <div class="field"><label for="cf-bhk">BHK</label>
            <select id="cf-bhk" class="select" formControlName="preferredBhk"><option [ngValue]="null">Any</option>
              @for (o of opts.bhk; track o.id) { <option [ngValue]="o.id">{{ o.name }}</option> }</select></div>
          <div class="field"><label for="cf-loc">Preferred locations</label><input id="cf-loc" class="input" formControlName="preferredLocation" list="cf-loc-list" placeholder="e.g. Shela, Bopal" />
            <datalist id="cf-loc-list">@for (l of localities(); track l.id) { <option [value]="l.name.split(',')[0]"></option> }</datalist>
            <span class="hint">Separate several with commas</span></div>
          <div class="field"><label for="cf-bmin">Budget min (₹)</label><input id="cf-bmin" class="input" type="number" formControlName="budgetMin" min="0" />
            <app-field-error [control]="form.controls.budgetMin" label="Budget" /></div>
          <div class="field"><label for="cf-bmax">Budget max (₹)</label><input id="cf-bmax" class="input" type="number" formControlName="budgetMax" min="0" /></div>
          <div class="field"><label class="required" for="cf-src">Source</label>
            <select id="cf-src" class="select" formControlName="source">@for (o of opts.leadSource; track o.id) { <option [ngValue]="o.id">{{ o.name }}</option> }</select></div>
          @if (!auth.hasRole('Agent')) {
            <div class="field"><label for="cf-agent">Assigned agent</label>
              <select id="cf-agent" class="select" formControlName="assignedAgentId"><option [ngValue]="null">Unassigned</option>
                @for (a of agents(); track a.id) { <option [ngValue]="a.id">{{ a.name }}</option> }</select></div>
          }
          <div class="field span-3"><label for="cf-notes">Notes</label><textarea id="cf-notes" class="textarea" rows="2" formControlName="notes" maxlength="1000"></textarea></div>
        </div>
        @if (error()) { <div class="form-alert mt-2" role="alert"><app-icon name="alert" [size]="15" /> {{ error() }}</div> }
      </form>
      <div modal-footer>
        <button type="button" class="btn btn--outline" (click)="visible.set(false)">Cancel</button>
        <button type="submit" form="cust-form" class="btn btn--primary" [disabled]="busy()">{{ busy() ? 'Saving…' : editId() ? 'Save Changes' : 'Add Customer' }}</button>
      </div>
    </app-modal>`,
  styleUrl: './dialogs.scss',
  styles: [`.span-3{grid-column:1/-1}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class CustomerFormDialogComponent {
  private readonly api = inject(CustomerApi);
  private readonly admin = inject(AdminApi);
  private readonly notify = inject(NotifyService);
  readonly auth = inject(AuthService);
  private readonly fb = inject(FormBuilder);
  readonly saved = output<CustomerDetail>();
  readonly opts = OPTS;
  readonly visible = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly editId = signal<number | null>(null);
  readonly agents = signal<LookupItem[]>([]);
  readonly localities = signal<LookupItem[]>([]);
  readonly types = signal<PropertyType[]>([]);
  toggleType(t: PropertyType): void {
    this.types.update(list => (list.includes(t) ? list.filter(x => x !== t) : [...list, t]));
    this.form.markAsDirty();
  }

  readonly form = this.fb.group({
    fullName: ['', [Validators.required, Validators.minLength(2)]],
    customerType: this.fb.nonNullable.control<CustomerType>('Buyer'),
    phone: ['', [Validators.required, AppValidators.phone]],
    alternatePhone: ['', AppValidators.phone],
    email: ['', AppValidators.email],
    city: ['Ahmedabad'],
    requirement: [''],
    preferredPropertyType: this.fb.control<PropertyType | null>(null),
    preferredBhk: this.fb.control<number | null>(null),
    preferredLocation: [''],
    budgetMin: this.fb.control<number | null>(null, Validators.min(0)),
    budgetMax: this.fb.control<number | null>(null, Validators.min(0)),
    source: this.fb.nonNullable.control<LeadSource>('Direct'),
    assignedAgentId: this.fb.control<number | null>(null),
    notes: ['']
  }, { validators: AppValidators.range('budgetMin', 'budgetMax', 'Min budget cannot exceed max budget') });

  open(c?: CustomerDetail): void {
    this.editId.set(c?.id ?? null);
    this.error.set(null);
    this.busy.set(false);
    this.admin.lookups().subscribe(l => { this.agents.set(l.agents); this.localities.set(l.localities); });
    this.types.set(c?.preferredPropertyTypes ?? []);
    this.form.reset({
      fullName: c?.fullName ?? '', customerType: c?.customerType ?? 'Buyer', phone: c?.phone ?? '', alternatePhone: c?.alternatePhone ?? '',
      email: c?.email ?? '', city: c?.city ?? 'Ahmedabad', requirement: c?.requirement ?? '', preferredPropertyType: c?.preferredPropertyType ?? null,
      preferredBhk: c?.preferredBhk ?? null, preferredLocation: c?.preferredLocation ?? '', budgetMin: c?.budgetMin ?? null, budgetMax: c?.budgetMax ?? null,
      source: c?.source ?? 'Direct', assignedAgentId: c?.assignedAgentId ?? this.auth.user()?.agentId ?? null, notes: c?.notes ?? ''
    });
    this.visible.set(true);
  }

  save(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const v = this.form.getRawValue();
    const dto = { ...v, fullName: v.fullName!, phone: v.phone!, alternatePhone: v.alternatePhone || null, email: v.email || null, city: v.city || null,
      requirement: v.requirement || null, preferredLocation: v.preferredLocation || null, notes: v.notes || null,
      preferredPropertyTypes: this.types(), preferredPropertyType: this.types()[0] ?? null };
    this.busy.set(true);
    this.error.set(null);
    const id = this.editId();
    (id ? this.api.update(id, dto) : this.api.create(dto)).subscribe({
      next: c => { this.busy.set(false); this.visible.set(false); this.notify.success(id ? 'Customer updated' : 'Customer added'); this.saved.emit(c); },
      error: e => { this.busy.set(false); applyServerErrors(this.form, fieldErrors(e)); this.error.set(problemMessage(e) ?? 'Could not save the customer.'); }
    });
  }
}
