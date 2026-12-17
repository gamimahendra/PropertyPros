import { ChangeDetectionStrategy, Component, DestroyRef, inject, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { ModalComponent, FieldErrorComponent } from '../../../shared/components/overlays.component';
import { PickerComponent } from '../../../shared/components/picker.component';
import { IconComponent } from '../../../shared/components/icon.component';
import { AdminApi, CustomerApi, SiteVisitApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { NotifyService } from '../../../core/services/ui.services';
import { LookupItem, PickerItem, SiteVisit, SiteVisitStatus } from '../../../core/models/models';
import { fieldErrors, problemMessage } from '../../../core/utils/errors';
import { AppValidators, applyServerErrors, defaultSlot, toLocalInput } from '../../../core/utils/validators';

export interface VisitPreset { customerId?: number | null; propertyId?: number | null; leadId?: number | null; agentId?: number | null; date?: Date | null; }

/** Schedule or edit a site visit. Clash detection (same agent, overlapping time) runs in the service. */
@Component({
  selector: 'app-visit-form-dialog',
  imports: [ReactiveFormsModule, ModalComponent, FieldErrorComponent, PickerComponent, IconComponent],
  template: `
    <app-modal [open]="visible()" [title]="editId() ? 'Edit Site Visit' : 'Schedule Site Visit'" width="640px" (closed)="visible.set(false)">
      <form [formGroup]="form" (ngSubmit)="save()" id="visit-form" novalidate>
        <div class="form-grid">
          <div class="field"><label class="required" for="vf-cust">Customer</label>
            <app-picker inputId="vf-cust" formControlName="customerId" [items]="customers()" placeholder="Search customer…" />
            <app-field-error [control]="form.controls.customerId" label="Customer" /></div>
          <div class="field"><label for="vf-lead">Related lead</label>
            <select id="vf-lead" class="select" formControlName="leadId">
              <option [ngValue]="null">{{ leads().length ? 'Not linked' : 'No open leads for this customer' }}</option>
              @for (l of leads(); track l.id) { <option [ngValue]="l.id">{{ l.name }}</option> }
            </select></div>
          <div class="field span-2"><label class="required" for="vf-prop">Property</label>
            <app-picker inputId="vf-prop" formControlName="propertyId" [items]="properties()" placeholder="Search title or PP code…" />
            <app-field-error [control]="form.controls.propertyId" label="Property" /></div>
          <div class="field"><label class="required" for="vf-date">Date & time</label>
            <input id="vf-date" class="input" type="datetime-local" formControlName="visitDate" />
            <app-field-error [control]="form.controls.visitDate" label="Date" /></div>
          <div class="field"><label for="vf-dur">Duration</label>
            <select id="vf-dur" class="select" formControlName="durationMinutes">
              @for (d of durations; track d) { <option [ngValue]="d">{{ d < 60 ? d + ' min' : d / 60 + ' hr' + (d > 60 ? 's' : '') }}</option> }
            </select></div>
          @if (!auth.hasRole('Agent')) {
            <div class="field"><label for="vf-agent">Agent</label>
              <select id="vf-agent" class="select" formControlName="agentId">
                <option [ngValue]="null">Property's agent</option>
                @for (a of agents(); track a.id) { <option [ngValue]="a.id">{{ a.name }}</option> }
              </select></div>
          }
          <div class="field"><label for="vf-status">Status</label>
            <select id="vf-status" class="select" formControlName="status">
              <option ngValue="Scheduled">Scheduled</option><option ngValue="Confirmed">Confirmed</option>
            </select></div>
          <div class="field span-2"><label for="vf-notes">Notes for the agent</label>
            <textarea id="vf-notes" class="textarea" rows="2" formControlName="notes" maxlength="500" placeholder="Parking, key pickup, who will attend…"></textarea></div>
        </div>
        @if (error()) { <div class="form-alert mt-2" role="alert"><app-icon name="alert" [size]="15" /> {{ error() }}</div> }
      </form>
      <div modal-footer>
        <button type="button" class="btn btn--outline" (click)="visible.set(false)">Cancel</button>
        <button type="submit" form="visit-form" class="btn btn--primary" [disabled]="busy()">{{ busy() ? 'Saving…' : editId() ? 'Save Changes' : 'Schedule Visit' }}</button>
      </div>
    </app-modal>`,
  styleUrl: './dialogs.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class VisitFormDialogComponent {
  private readonly api = inject(SiteVisitApi);
  private readonly admin = inject(AdminApi);
  private readonly customerApi = inject(CustomerApi);
  private readonly notify = inject(NotifyService);
  readonly auth = inject(AuthService);
  private readonly fb = inject(FormBuilder);
  readonly saved = output<SiteVisit>();

  readonly visible = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly editId = signal<number | null>(null);
  readonly customers = signal<PickerItem[]>([]);
  readonly properties = signal<PickerItem[]>([]);
  readonly leads = signal<PickerItem[]>([]);
  readonly agents = signal<LookupItem[]>([]);
  readonly durations = [30, 45, 60, 90, 120];

  readonly form = this.fb.group({
    customerId: this.fb.control<number | null>(null, Validators.required),
    leadId: this.fb.control<number | null>(null),
    propertyId: this.fb.control<number | null>(null, Validators.required),
    visitDate: ['', [Validators.required]],
    durationMinutes: this.fb.nonNullable.control(60),
    agentId: this.fb.control<number | null>(null),
    status: this.fb.nonNullable.control<SiteVisitStatus>('Scheduled'),
    notes: ['']
  });

  constructor() {
    this.form.controls.customerId.valueChanges.pipe(takeUntilDestroyed(inject(DestroyRef))).subscribe(id => this.loadLeads(id));
  }

  open(visit?: SiteVisit, preset: VisitPreset = {}): void {
    this.error.set(null);
    this.busy.set(false);
    this.editId.set(visit?.id ?? null);
    forkJoin([this.customerApi.picker(), this.admin.propertyPicker(), this.admin.lookups()]).subscribe(([c, p, l]) => {
      this.customers.set(c); this.properties.set(p); this.agents.set(l.agents);
    });
    const date = visit?.visitDate ?? preset.date ?? null;
    this.form.reset({
      customerId: visit?.customerId ?? preset.customerId ?? null, leadId: visit?.leadId ?? preset.leadId ?? null,
      propertyId: visit?.propertyId ?? preset.propertyId ?? null, visitDate: date ? toLocalInput(date) : defaultSlot(1, 11),
      durationMinutes: visit?.durationMinutes ?? 60, agentId: visit?.agentId ?? preset.agentId ?? null,
      status: visit?.status === 'Confirmed' ? 'Confirmed' : 'Scheduled', notes: visit?.notes ?? ''
    });
    this.form.controls.visitDate.setValidators(visit ? [Validators.required] : [Validators.required, AppValidators.future]);
    this.form.controls.visitDate.updateValueAndValidity();
    this.loadLeads(this.form.controls.customerId.value, visit?.leadId ?? preset.leadId ?? null);
    this.visible.set(true);
  }

  private loadLeads(customerId: number | null, keep: number | null = null): void {
    if (!customerId) { this.leads.set([]); return; }
    this.admin.leadPicker(customerId).subscribe(list => {
      this.leads.set(list);
      const current = keep ?? this.form.controls.leadId.value;
      this.form.controls.leadId.setValue(list.some(l => l.id === current) ? current : list.length === 1 ? list[0]!.id : null, { emitEvent: false });
    });
  }

  save(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const v = this.form.getRawValue();
    const dto = { ...v, visitDate: new Date(v.visitDate!).toISOString(), notes: v.notes || null };
    this.busy.set(true);
    this.error.set(null);
    const id = this.editId();
    (id ? this.api.update(id, dto) : this.api.create(dto)).subscribe({
      next: visit => { this.busy.set(false); this.visible.set(false); this.notify.success(id ? 'Visit updated' : 'Site visit scheduled'); this.saved.emit(visit); },
      error: e => { this.busy.set(false); applyServerErrors(this.form, fieldErrors(e)); this.error.set(problemMessage(e) ?? 'Could not save the visit.'); }
    });
  }
}
