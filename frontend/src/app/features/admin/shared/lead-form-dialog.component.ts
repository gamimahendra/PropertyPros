import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { ModalComponent, FieldErrorComponent } from '../../../shared/components/overlays.component';
import { PickerComponent } from '../../../shared/components/picker.component';
import { IconComponent } from '../../../shared/components/icon.component';
import { AdminApi, CustomerApi, LeadApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { NotifyService } from '../../../core/services/ui.services';
import { LeadItem, LeadPriority, LeadSource, LeadStatus, LookupItem, PickerItem, PropertyPurpose, PropertyType } from '../../../core/models/models';
import { fieldErrors, problemMessage } from '../../../core/utils/errors';
import { AppValidators, applyServerErrors, toLocalInput } from '../../../core/utils/validators';
import { OPTS, defaultFollowUpDate } from './admin-helpers';

/** Create / edit a lead. New leads can pick an existing customer or create one inline. */
@Component({
  selector: 'app-lead-form-dialog',
  imports: [ReactiveFormsModule, ModalComponent, FieldErrorComponent, PickerComponent, IconComponent],
  template: `
    <app-modal [open]="visible()" [title]="editId() ? 'Edit Lead' : 'Add Lead'" [subtitle]="editId() ? code() : 'Capture a new enquiry and its first follow-up'" width="720px" (closed)="close()">
      <form [formGroup]="form" (ngSubmit)="save()" id="lead-form" novalidate>
        @if (!editId()) {
          <div class="dlg-section">Customer</div>
          <div class="segmented mb-2" role="group" aria-label="Customer">
            <button type="button" [class.is-active]="!newCustomer()" (click)="setNewCustomer(false)">Existing customer</button>
            <button type="button" [class.is-active]="newCustomer()" (click)="setNewCustomer(true)">New customer</button>
          </div>
          @if (newCustomer()) {
            <div class="form-grid form-grid--3">
              <div class="field"><label class="required" for="lf-cn">Name</label><input id="lf-cn" class="input" formControlName="customerName" />
                <app-field-error [control]="form.controls.customerName" label="Name" /></div>
              <div class="field"><label class="required" for="lf-cp">Phone</label><input id="lf-cp" class="input" type="tel" formControlName="customerPhone" placeholder="+91 98xxx xxxxx" />
                <app-field-error [control]="form.controls.customerPhone" label="Phone" /></div>
              <div class="field"><label for="lf-ce">Email</label><input id="lf-ce" class="input" type="email" formControlName="customerEmail" />
                <app-field-error [control]="form.controls.customerEmail" label="Email" /></div>
            </div>
          } @else {
            <div class="field"><label class="required" for="lf-cust">Customer</label>
              <app-picker inputId="lf-cust" formControlName="customerId" [items]="customers()" placeholder="Search by name or phone…" />
              <app-field-error [control]="form.controls.customerId" label="Customer" /></div>
          }
        }

        <div class="dlg-section">Requirement</div>
        <div class="form-grid">
          <div class="field span-2"><label for="lf-prop">Interested property</label>
            <app-picker inputId="lf-prop" formControlName="propertyId" [items]="properties()" placeholder="Optional — search title or PP code" /></div>
          <div class="field span-2"><label for="lf-req">Requirement</label>
            <input id="lf-req" class="input" formControlName="requirement" placeholder="e.g. 3 BHK near SG Highway, ready to move" maxlength="300" /></div>
          <div class="field"><label for="lf-purpose">Looking to</label>
            <select id="lf-purpose" class="select" formControlName="purpose">
              <option [ngValue]="null">Not specified</option>
              <option ngValue="Sale">Buy</option><option ngValue="Rent">Rent</option>
            </select></div>
          <div class="field"><label for="lf-type">Property type</label>
            <select id="lf-type" class="select" formControlName="propertyType">
              <option [ngValue]="null">Any</option>
              @for (o of opts.propertyType; track o.id) { <option [ngValue]="o.id">{{ o.name }}</option> }
            </select></div>
          <div class="field"><label for="lf-bhk">BHK</label>
            <select id="lf-bhk" class="select" formControlName="bhk">
              <option [ngValue]="null">Any</option>
              @for (o of opts.bhk; track o.id) { <option [ngValue]="o.id">{{ o.name }}</option> }
            </select></div>
          <div class="field"><label for="lf-loc">Preferred location</label>
            <input id="lf-loc" class="input" formControlName="preferredLocation" placeholder="e.g. Shela, South Bopal" /></div>
          <div class="field"><label for="lf-bmin">Budget min (₹)</label>
            <input id="lf-bmin" class="input" type="number" inputmode="numeric" formControlName="budgetMin" min="0" />
            <app-field-error [control]="form.controls.budgetMin" label="Budget" /></div>
          <div class="field"><label for="lf-bmax">Budget max (₹)</label>
            <input id="lf-bmax" class="input" type="number" inputmode="numeric" formControlName="budgetMax" min="0" /></div>
        </div>

        <div class="dlg-section">Pipeline</div>
        <div class="form-grid form-grid--3">
          <div class="field"><label class="required" for="lf-src">Source</label>
            <select id="lf-src" class="select" formControlName="source">@for (o of opts.leadSource; track o.id) { <option [ngValue]="o.id">{{ o.name }}</option> }</select></div>
          <div class="field"><label class="required" for="lf-pri">Priority</label>
            <select id="lf-pri" class="select" formControlName="priority">@for (o of opts.priority; track o.id) { <option [ngValue]="o.id">{{ o.name }}</option> }</select></div>
          <div class="field"><label class="required" for="lf-status">Status</label>
            <select id="lf-status" class="select" formControlName="status">@for (o of opts.leadStatusOpen; track o.id) { <option [ngValue]="o.id">{{ o.name }}</option> }</select></div>
          @if (auth.can('leads.assign')) {
            <div class="field"><label for="lf-agent">Assigned agent</label>
              <select id="lf-agent" class="select" formControlName="assignedAgentId">
                <option [ngValue]="null">Unassigned</option>
                @for (a of agents(); track a.id) { <option [ngValue]="a.id">{{ a.name }}</option> }
              </select></div>
          }
          @if (!editId()) {
            <div class="field"><label for="lf-next">First follow-up</label>
              <input id="lf-next" class="input" type="datetime-local" formControlName="nextFollowUpDate" /></div>
          }
          <div class="field span-2" [class.span-3]="!editId()"><label for="lf-notes">Notes</label>
            <textarea id="lf-notes" class="textarea" rows="2" formControlName="notes" maxlength="1000"></textarea></div>
        </div>
        @if (error()) { <div class="form-alert mt-2" role="alert"><app-icon name="alert" [size]="15" /> {{ error() }}</div> }
      </form>
      <div modal-footer>
        <button type="button" class="btn btn--outline" (click)="close()">Cancel</button>
        <button type="submit" form="lead-form" class="btn btn--primary" [disabled]="busy()">{{ busy() ? 'Saving…' : editId() ? 'Save Changes' : 'Create Lead' }}</button>
      </div>
    </app-modal>`,
  styleUrl: './dialogs.scss',
  styles: [`.span-3{grid-column:1/-1}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class LeadFormDialogComponent {
  private readonly api = inject(LeadApi);
  private readonly admin = inject(AdminApi);
  private readonly customerApi = inject(CustomerApi);
  private readonly notify = inject(NotifyService);
  readonly auth = inject(AuthService);
  private readonly fb = inject(FormBuilder);
  readonly saved = output<LeadItem>();
  readonly opts = OPTS;

  readonly visible = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly editId = signal<number | null>(null);
  readonly code = signal('');
  readonly newCustomer = signal(false);
  readonly customers = signal<PickerItem[]>([]);
  readonly properties = signal<PickerItem[]>([]);
  readonly agents = signal<LookupItem[]>([]);

  readonly form = this.fb.group({
    customerId: this.fb.control<number | null>(null),
    customerName: [''],
    customerPhone: [''],
    customerEmail: ['', AppValidators.email],
    propertyId: this.fb.control<number | null>(null),
    requirement: [''],
    purpose: this.fb.control<PropertyPurpose | null>(null),
    propertyType: this.fb.control<PropertyType | null>(null),
    bhk: this.fb.control<number | null>(null),
    preferredLocation: [''],
    budgetMin: this.fb.control<number | null>(null, Validators.min(0)),
    budgetMax: this.fb.control<number | null>(null, Validators.min(0)),
    source: this.fb.nonNullable.control<LeadSource>('Direct', Validators.required),
    priority: this.fb.nonNullable.control<LeadPriority>('Medium', Validators.required),
    status: this.fb.nonNullable.control<LeadStatus>('New', Validators.required),
    assignedAgentId: this.fb.control<number | null>(null),
    nextFollowUpDate: [''],
    notes: ['']
  }, { validators: AppValidators.range('budgetMin', 'budgetMax', 'Min budget cannot exceed max budget') });

  open(lead?: LeadItem, preset: Partial<Pick<LeadItem, 'customerId' | 'propertyId' | 'requirement' | 'budgetMin' | 'budgetMax' | 'preferredLocation' | 'propertyType' | 'bhk'>> = {}): void {
    this.error.set(null);
    this.busy.set(false);
    this.editId.set(lead?.id ?? null);
    this.code.set(lead ? `${lead.leadCode} · ${lead.customerName}` : '');
    forkJoin([this.customerApi.picker(), this.admin.propertyPicker(), this.admin.lookups()]).subscribe(([c, p, l]) => {
      this.customers.set(c); this.properties.set(p); this.agents.set(l.agents);
    });
    this.form.reset({
      customerId: lead?.customerId ?? preset.customerId ?? null, customerName: '', customerPhone: '', customerEmail: '',
      propertyId: lead?.propertyId ?? preset.propertyId ?? null, requirement: lead?.requirement ?? preset.requirement ?? '', purpose: lead?.purpose ?? null,
      propertyType: lead?.propertyType ?? preset.propertyType ?? null, bhk: lead?.bhk ?? preset.bhk ?? null, preferredLocation: lead?.preferredLocation ?? preset.preferredLocation ?? '',
      budgetMin: lead?.budgetMin ?? preset.budgetMin ?? null, budgetMax: lead?.budgetMax ?? preset.budgetMax ?? null, source: lead?.source ?? 'Direct', priority: lead?.priority ?? 'Medium',
      status: lead?.status === 'Converted' || lead?.status === 'Lost' ? 'Contacted' : lead?.status ?? 'New',
      assignedAgentId: lead?.assignedAgentId ?? this.auth.user()?.agentId ?? null,
      nextFollowUpDate: toLocalInput(defaultFollowUpDate(4)), notes: lead?.notes ?? ''
    });
    this.setNewCustomer(false);
    this.visible.set(true);
  }

  setNewCustomer(v: boolean): void {
    this.newCustomer.set(v);
    const c = this.form.controls;
    const isNew = v && !this.editId();
    c.customerId.setValidators(!isNew && !this.editId() ? Validators.required : null);
    c.customerName.setValidators(isNew ? [Validators.required, Validators.minLength(2)] : null);
    c.customerPhone.setValidators(isNew ? [Validators.required, AppValidators.phone] : null);
    [c.customerId, c.customerName, c.customerPhone].forEach(x => x.updateValueAndValidity());
  }

  close(): void { this.visible.set(false); }

  save(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); this.error.set('Please fix the highlighted fields.'); return; }
    const v = this.form.getRawValue();
    const dto = {
      customerId: this.newCustomer() ? null : v.customerId, customerName: v.customerName, customerPhone: v.customerPhone, customerEmail: v.customerEmail,
      propertyId: v.propertyId, requirement: v.requirement, purpose: v.purpose, budgetMin: v.budgetMin, budgetMax: v.budgetMax,
      preferredLocation: v.preferredLocation, propertyType: v.propertyType, bhk: v.bhk, source: v.source, assignedAgentId: v.assignedAgentId,
      status: v.status, priority: v.priority, nextFollowUpDate: v.nextFollowUpDate || null, notes: v.notes
    };
    this.busy.set(true);
    this.error.set(null);
    const id = this.editId();
    (id ? this.api.update(id, dto) : this.api.create(dto)).subscribe({
      next: lead => { this.busy.set(false); this.visible.set(false); this.notify.success(id ? 'Lead updated' : `Lead ${lead.leadCode} created`); this.saved.emit(lead); },
      error: e => { this.busy.set(false); applyServerErrors(this.form, fieldErrors(e)); this.error.set(problemMessage(e) ?? 'Could not save the lead.'); }
    });
  }
}
