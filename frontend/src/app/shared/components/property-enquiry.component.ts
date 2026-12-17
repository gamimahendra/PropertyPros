import { ChangeDetectionStrategy, Component, effect, inject, input, signal, untracked } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { IconComponent } from './icon.component';
import { FieldErrorComponent } from './overlays.component';
import { PublicApi } from '../../core/services/data.services';
import { AuthService } from '../../core/services/auth.service';
import { NotifyService } from '../../core/services/ui.services';
import { PropertyDetail } from '../../core/models/models';
import { fieldErrors, problemMessage } from '../../core/utils/errors';
import { AppValidators, applyServerErrors } from '../../core/utils/validators';

/**
 * Inline enquiry form on the property details page (Reactive Forms).
 * The enquiry is sent to the PropertyPro API, which saves the customer and a new lead in SQL Server —
 * no email, SMS or WhatsApp message is actually sent.
 */
@Component({
  selector: 'app-property-enquiry',
  imports: [ReactiveFormsModule, IconComponent, FieldErrorComponent],
  template: `
    @if (sent(); as ref) {
      <div class="pe__done" role="status">
        <span class="pe__ok"><app-icon name="check" [size]="26" /></span>
        <div>
          <h3>Enquiry recorded</h3>
          <p>Thanks, {{ sentName() }}. Your enquiry about <strong>{{ property().title }}</strong> has been saved (reference <strong>{{ ref }}</strong>).</p>
          <button type="button" class="btn btn--outline btn--sm mt-1" (click)="reset()">Send another enquiry</button>
        </div>
      </div>
    } @else {
      <form [formGroup]="form" (ngSubmit)="submit()" novalidate [attr.aria-label]="'Enquire about ' + property().title">
        <div class="form-grid">
          <div class="field"><label class="required" for="pe-name">Full name</label>
            <input id="pe-name" class="input" formControlName="name" autocomplete="name" placeholder="e.g. Rahul Patel" />
            <app-field-error [control]="form.controls.name" label="Name" /></div>
          <div class="field"><label class="required" for="pe-phone">Phone</label>
            <input id="pe-phone" class="input" type="tel" formControlName="phone" autocomplete="tel" placeholder="+91 98765 43210" />
            <app-field-error [control]="form.controls.phone" label="Phone" /></div>
          <div class="field span-2"><label class="required" for="pe-email">Email</label>
            <input id="pe-email" class="input" type="email" formControlName="email" autocomplete="email" placeholder="you@example.com" />
            <app-field-error [control]="form.controls.email" label="Email" /></div>
          <div class="field span-2"><label class="required" for="pe-msg">Message</label>
            <textarea id="pe-msg" class="textarea" rows="4" formControlName="message" maxlength="1000"></textarea>
            <span class="hint">{{ form.controls.message.value.length }}/1000</span>
            <app-field-error [control]="form.controls.message" label="Message" /></div>
        </div>
        @if (error()) { <div class="form-alert mt-2" role="alert"><app-icon name="alert" [size]="15" /> {{ error() }}</div> }
        <div class="pe__foot">
          <button type="submit" class="btn btn--accent" [disabled]="busy()"><app-icon name="message" [size]="16" /> {{ busy() ? 'Saving…' : 'Send Enquiry' }}</button>
          <span class="muted text-xs">Our advisor gets your enquiry right away and will call you back.</span>
        </div>
      </form>
    }`,
  styles: [`
    .pe__foot{display:flex;gap:12px;align-items:center;flex-wrap:wrap;margin-top:16px}
    .pe__done{display:flex;gap:16px;align-items:flex-start;padding:4px 0}
    .pe__done h3{margin:0 0 6px;font-size:var(--pp-text-lg)}.pe__done p{margin:0 0 8px;color:var(--pp-ink-600);line-height:1.6}
    .pe__ok{width:52px;height:52px;border-radius:50%;background:var(--pp-green-50);color:var(--pp-green-600);display:grid;place-items:center;flex:none}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PropertyEnquiryComponent {
  readonly property = input.required<PropertyDetail>();
  private readonly api = inject(PublicApi);
  private readonly auth = inject(AuthService);
  private readonly notify = inject(NotifyService);

  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly sent = signal<string | null>(null);
  readonly sentName = signal('');
  readonly form = inject(FormBuilder).nonNullable.group({
    name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(80)]],
    email: ['', [Validators.required, AppValidators.email]],
    phone: ['', [Validators.required, AppValidators.phone]],
    message: ['', [Validators.required, Validators.minLength(10), Validators.maxLength(1000)]]
  });

  constructor() {
    effect(() => {
      const p = this.property();
      untracked(() => this.prefill(p));
    });
  }

  private prefill(p: PropertyDetail): void {
    const u = this.auth.user();
    this.sent.set(null);
    this.form.reset({
      name: u?.fullName ?? '', email: u?.email ?? '', phone: u?.phone ?? '',
      message: `Hi, I'm interested in ${p.title} (${p.propertyCode}) in ${p.locality}. Please share more details and available visit slots.`
    });
  }

  submit(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.error.set(null);
    this.api.enquiry({ name: v.name, phone: v.phone, email: v.email, message: v.message, propertyId: this.property().id }).subscribe({
      next: r => { this.busy.set(false); this.sentName.set(v.name.split(' ')[0]!); this.sent.set(r.reference); this.notify.success('Enquiry saved'); },
      error: e => { this.busy.set(false); applyServerErrors(this.form, fieldErrors(e)); this.error.set(problemMessage(e) ?? 'Could not save your enquiry.'); }
    });
  }

  reset(): void { this.prefill(this.property()); }
}
