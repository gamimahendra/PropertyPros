import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ModalComponent, FieldErrorComponent } from '../../../shared/components/overlays.component';
import { IconComponent } from '../../../shared/components/icon.component';
import { SiteVisitApi } from '../../../core/services/data.services';
import { NotifyService } from '../../../core/services/ui.services';
import { SiteVisit } from '../../../core/models/models';
import { fieldErrors, problemMessage } from '../../../core/utils/errors';
import { AppValidators, applyServerErrors, defaultSlot } from '../../../core/utils/validators';

/** Record a visit's outcome (feedback + rating) or move it to another slot. */
@Component({
  selector: 'app-visit-action-dialog',
  imports: [ReactiveFormsModule, ModalComponent, FieldErrorComponent, IconComponent],
  template: `
    <app-modal [open]="visible()" [title]="mode() === 'complete' ? 'Complete Site Visit' : 'Reschedule Site Visit'"
               [subtitle]="visit() ? visit()!.customerName + ' · ' + visit()!.propertyTitle : null" width="520px" (closed)="visible.set(false)">
      <form [formGroup]="form" (ngSubmit)="save()" id="va-form" novalidate>
        @if (mode() === 'complete') {
          <div class="field"><span class="label">How interested was the customer?</span>
            <div class="stars" role="radiogroup" aria-label="Rating">
              @for (n of [1, 2, 3, 4, 5]; track n) {
                <button type="button" role="radio" [attr.aria-checked]="form.controls.rating.value === n" [attr.aria-label]="n + ' out of 5'" (click)="form.controls.rating.setValue(n)">
                  <app-icon [name]="(form.controls.rating.value ?? 0) >= n ? 'star-filled' : 'star'" [size]="26" /></button>
              }
            </div></div>
          <div class="field mt-2"><label class="required" for="va-fb">Feedback</label>
            <textarea id="va-fb" class="textarea" rows="3" formControlName="feedback" maxlength="500" placeholder="Liked the layout; wants to see the 12th floor unit"></textarea>
            <app-field-error [control]="form.controls.feedback" label="Feedback" /></div>
        } @else {
          <div class="field"><label class="required" for="va-date">New date & time</label>
            <input id="va-date" class="input" type="datetime-local" formControlName="date" />
            <app-field-error [control]="form.controls.date" label="Date" /></div>
          <div class="field mt-2"><label for="va-reason">Reason</label>
            <input id="va-reason" class="input" formControlName="reason" maxlength="200" placeholder="Customer requested evening slot" /></div>
        }
        @if (error()) { <div class="form-alert mt-2" role="alert"><app-icon name="alert" [size]="15" /> {{ error() }}</div> }
      </form>
      <div modal-footer>
        <button type="button" class="btn btn--outline" (click)="visible.set(false)">Cancel</button>
        <button type="submit" form="va-form" class="btn btn--primary" [disabled]="busy()">{{ busy() ? 'Saving…' : mode() === 'complete' ? 'Mark Completed' : 'Reschedule' }}</button>
      </div>
    </app-modal>`,
  styles: [`.stars{display:flex;gap:4px}.stars button{border:0;background:none;padding:2px;cursor:pointer;color:var(--pp-orange-500)}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class VisitActionDialogComponent {
  private readonly api = inject(SiteVisitApi);
  private readonly notify = inject(NotifyService);
  readonly saved = output<void>();
  readonly visible = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly mode = signal<'complete' | 'reschedule'>('complete');
  readonly visit = signal<SiteVisit | null>(null);
  readonly form = inject(FormBuilder).group({ rating: [4 as number | null], feedback: [''], date: [''], reason: [''] });

  open(mode: 'complete' | 'reschedule', v: SiteVisit): void {
    this.mode.set(mode);
    this.visit.set(v);
    this.error.set(null);
    this.busy.set(false);
    this.form.reset({ rating: 4, feedback: '', date: defaultSlot(1, 11), reason: '' });
    const c = this.form.controls;
    c.feedback.setValidators(mode === 'complete' ? [Validators.required, Validators.minLength(3)] : null);
    c.date.setValidators(mode === 'reschedule' ? [Validators.required, AppValidators.future] : null);
    c.feedback.updateValueAndValidity();
    c.date.updateValueAndValidity();
    this.visible.set(true);
  }

  save(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const v = this.form.getRawValue();
    const id = this.visit()!.id;
    this.busy.set(true);
    const req$ = this.mode() === 'complete' ? this.api.setStatus(id, 'Completed', v.feedback, v.rating) : this.api.reschedule(id, new Date(v.date!).toISOString(), v.reason);
    req$.subscribe({
      next: () => { this.busy.set(false); this.visible.set(false); this.notify.success(this.mode() === 'complete' ? 'Visit completed' : 'Visit rescheduled'); this.saved.emit(); },
      error: e => { this.busy.set(false); applyServerErrors(this.form, fieldErrors(e)); this.error.set(problemMessage(e) ?? 'Could not save.'); }
    });
  }
}
