import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ModalComponent, FieldErrorComponent } from '../../../shared/components/overlays.component';
import { PickerComponent } from '../../../shared/components/picker.component';
import { IconComponent } from '../../../shared/components/icon.component';
import { AdminApi, LeadApi } from '../../../core/services/data.services';
import { NotifyService } from '../../../core/services/ui.services';
import { LeadItem, PickerItem } from '../../../core/models/models';
import { fieldErrors, problemMessage } from '../../../core/utils/errors';
import { applyServerErrors, toDateInput } from '../../../core/utils/validators';
import { formatPrice } from '../../../core/utils/format';

/** Closing actions for a lead: Convert (records the deal, marks the property sold/rented) or Mark Lost (with reason). */
@Component({
  selector: 'app-lead-action-dialog',
  imports: [ReactiveFormsModule, ModalComponent, FieldErrorComponent, PickerComponent, IconComponent],
  template: `
    <app-modal [open]="visible()" [title]="mode() === 'convert' ? 'Convert Lead' : 'Mark Lead as Lost'" [subtitle]="lead() ? lead()!.leadCode + ' · ' + lead()!.customerName : null" width="540px" (closed)="visible.set(false)">
      @if (mode() === 'convert') {
        <form [formGroup]="convertForm" (ngSubmit)="save()" id="la-form" novalidate>
          <div class="dlg-intro"><app-icon name="award" [size]="20" /> Converting records the deal and marks the property as Sold or Rented.</div>
          <div class="form-grid">
            <div class="field span-2"><label class="required" for="la-prop">Property</label>
              <app-picker inputId="la-prop" formControlName="propertyId" [items]="properties()" placeholder="Search property…" />
              <app-field-error [control]="convertForm.controls.propertyId" label="Property" /></div>
            <div class="field"><label class="required" for="la-val">Deal value (₹)</label>
              <input id="la-val" class="input" type="number" inputmode="numeric" formControlName="dealValue" min="1" />
              @if (convertForm.controls.dealValue.value) { <span class="hint">{{ price(convertForm.controls.dealValue.value) }}</span> }
              <app-field-error [control]="convertForm.controls.dealValue" label="Deal value" /></div>
            <div class="field"><label for="la-com">Commission (₹)</label>
              <input id="la-com" class="input" type="number" inputmode="numeric" formControlName="commission" min="0" />
              <app-field-error [control]="convertForm.controls.commission" label="Commission" /></div>
            <div class="field"><label class="required" for="la-date">Closed on</label>
              <input id="la-date" class="input" type="date" formControlName="closedDate" [max]="today" />
              <app-field-error [control]="convertForm.controls.closedDate" label="Closing date" /></div>
          </div>
        </form>
      } @else {
        <form [formGroup]="lostForm" (ngSubmit)="save()" id="la-form" novalidate>
          <div class="field"><span class="label">Common reasons</span>
            <div class="choice-grid">
              @for (r of reasons; track r) { <button type="button" class="choice" [class.is-on]="lostForm.controls.reason.value === r" (click)="lostForm.controls.reason.setValue(r)">{{ r }}</button> }
            </div></div>
          <div class="field mt-2"><label class="required" for="la-reason">Reason</label>
            <textarea id="la-reason" class="textarea" rows="3" formControlName="reason" maxlength="300"></textarea>
            <app-field-error [control]="lostForm.controls.reason" label="Reason" /></div>
        </form>
      }
      @if (error()) { <div class="form-alert mt-2" role="alert"><app-icon name="alert" [size]="15" /> {{ error() }}</div> }
      <div modal-footer>
        <button type="button" class="btn btn--outline" (click)="visible.set(false)">Cancel</button>
        <button type="submit" form="la-form" class="btn" [class.btn--success]="mode() === 'convert'" [class.btn--danger]="mode() === 'lost'" [disabled]="busy()">
          {{ busy() ? 'Saving…' : mode() === 'convert' ? 'Convert to Deal' : 'Mark as Lost' }}</button>
      </div>
    </app-modal>`,
  styleUrl: './dialogs.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class LeadActionDialogComponent {
  private readonly api = inject(LeadApi);
  private readonly admin = inject(AdminApi);
  private readonly notify = inject(NotifyService);
  private readonly fb = inject(FormBuilder);
  readonly saved = output<void>();
  readonly visible = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly mode = signal<'convert' | 'lost'>('convert');
  readonly lead = signal<LeadItem | null>(null);
  readonly properties = signal<PickerItem[]>([]);
  readonly today = toDateInput(new Date());
  readonly reasons = ['Budget mismatch', 'Bought elsewhere', 'Location not suitable', 'Not responding', 'Plan postponed', 'Loan not approved'];

  readonly convertForm = this.fb.group({
    propertyId: this.fb.control<number | null>(null, Validators.required),
    dealValue: this.fb.control<number | null>(null, [Validators.required, Validators.min(1)]),
    commission: this.fb.control<number | null>(null, Validators.min(0)),
    closedDate: [this.today, Validators.required]
  });
  readonly lostForm = this.fb.nonNullable.group({ reason: ['', [Validators.required, Validators.minLength(3)]] });

  open(mode: 'convert' | 'lost', lead: LeadItem): void {
    this.mode.set(mode);
    this.lead.set(lead);
    this.error.set(null);
    this.busy.set(false);
    if (mode === 'convert') {
      this.admin.propertyPicker().subscribe(p => this.properties.set(p));
      const value = lead.budgetMax ?? lead.budgetMin ?? null;
      this.convertForm.reset({ propertyId: lead.propertyId, dealValue: value, commission: value ? Math.round(value * 0.01) : null, closedDate: this.today });
    } else {
      this.lostForm.reset({ reason: '' });
    }
    this.visible.set(true);
  }

  price(v: number): string { return formatPrice(v); }

  save(): void {
    const l = this.lead()!;
    const form = this.mode() === 'convert' ? this.convertForm : this.lostForm;
    if (form.invalid) { form.markAllAsTouched(); return; }
    this.busy.set(true);
    this.error.set(null);
    const v = this.convertForm.getRawValue();
    const req$: Observable<unknown> = this.mode() === 'convert'
      ? this.api.convert(l.id, { propertyId: v.propertyId!, dealValue: v.dealValue!, commission: v.commission, closedDate: v.closedDate })
      : this.api.markLost(l.id, this.lostForm.getRawValue().reason);
    req$.subscribe({
      next: () => {
        this.busy.set(false);
        this.visible.set(false);
        this.notify.success(this.mode() === 'convert' ? 'Lead converted — deal recorded' : 'Lead marked as lost');
        this.saved.emit();
      },
      error: e => { this.busy.set(false); applyServerErrors(form, fieldErrors(e)); this.error.set(problemMessage(e) ?? 'Could not save.'); }
    });
  }
}
