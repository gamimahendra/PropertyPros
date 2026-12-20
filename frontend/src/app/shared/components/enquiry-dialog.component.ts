import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { IconComponent } from './icon.component';
import { ImgFallbackDirective } from './property-card.component';
import { FieldErrorComponent, ModalComponent } from './overlays.component';
import { EnquiryDialogService } from './enquiry-dialog.service';
import { PublicApi } from '../../core/services/data.services';
import { NotifyService } from '../../core/services/ui.services';
import { AuthService } from '../../core/services/auth.service';
import { problemMessage } from '../../core/utils/errors';
import { AppValidators, defaultSlot, toLocalInput } from '../../core/utils/validators';
import { imageUrl, listingPrice } from '../../core/utils/format';

/** App-wide enquiry / schedule-visit / call-back dialog. Submissions become leads in the CRM (via the API). */
@Component({
  selector: 'app-enquiry-dialog',
  imports: [ReactiveFormsModule, IconComponent, ImgFallbackDirective, ModalComponent, FieldErrorComponent],
  template: `
    <app-modal [open]="state().open" [title]="title()" width="520px" (closed)="dialog.close()">
      @if (done()) {
        <div class="eq__done">
          <div class="eq__done-icon"><app-icon name="check" [size]="30" /></div>
          <h3>Request received</h3>
          <p>{{ done() }}</p>
          <p class="muted text-sm">Reference: <strong>{{ reference() }}</strong></p>
        </div>
      } @else {
        @if (state().property; as p) {
          <div class="eq__prop">
            <img [src]="img(p.coverImageUrl)" alt="" appImgFallback />
            <div><div class="fw-700">{{ p.title }}</div><div class="muted text-sm">{{ p.locality }} · {{ price(p) }}</div></div>
          </div>
        }
        <form [formGroup]="form" (ngSubmit)="submit()" id="eq-form" novalidate>
          <div class="form-grid">
            <div class="field span-2">
              <label class="required" for="eq-name">Your name</label>
              <input id="eq-name" class="input" formControlName="name" placeholder="e.g. Rahul Patel" maxlength="120" autocomplete="name" />
              <app-field-error [control]="form.controls.name" label="Name" />
            </div>
            <div class="field">
              <label class="required" for="eq-phone">Mobile number</label>
              <input id="eq-phone" class="input" formControlName="phone" type="tel" placeholder="+91 98765 43210" maxlength="16" autocomplete="tel" />
              <app-field-error [control]="form.controls.phone" label="Mobile number" />
            </div>
            <div class="field">
              <label for="eq-email">Email</label>
              <input id="eq-email" class="input" formControlName="email" type="email" placeholder="you@example.com" autocomplete="email" />
              <app-field-error [control]="form.controls.email" label="Email" />
            </div>
            @if (state().mode === 'visit') {
              <div class="field span-2">
                <label class="required" for="eq-date">Preferred date & time</label>
                <input id="eq-date" class="input" formControlName="date" type="datetime-local" [min]="minDate" />
                <app-field-error [control]="form.controls.date" label="Visit date" />
                <span class="hint">Visits are available 9:00 AM – 7:00 PM, all days.</span>
              </div>
            }
            <div class="field span-2">
              <label for="eq-msg">Message</label>
              <textarea id="eq-msg" class="textarea" formControlName="message" rows="3" maxlength="1000" [placeholder]="messagePlaceholder()"></textarea>
            </div>
          </div>
          @if (error()) { <div class="form-alert mt-2"><app-icon name="alert" [size]="16" /> {{ error() }}</div> }
          <p class="eq__privacy"><app-icon name="info" [size]="12" /> We use your details only to respond to this request.</p>
        </form>
      }
      <div modal-footer>
        @if (done()) {
          <button class="btn btn--primary" type="button" (click)="dialog.close()">Done</button>
        } @else {
          <button type="button" class="btn btn--outline" (click)="dialog.close()">Cancel</button>
          <button type="submit" form="eq-form" class="btn btn--accent" [disabled]="busy()">
            @if (busy()) { Sending… } @else { <app-icon [name]="state().mode === 'visit' ? 'calendar-check' : 'message'" [size]="17" /> {{ cta() }} }
          </button>
        }
      </div>
    </app-modal>`,
  styles: [`
    .eq__prop{display:flex;gap:12px;align-items:center;padding:10px;border:1px solid var(--pp-border);border-radius:12px;margin-bottom:16px;background:var(--pp-ink-50)}
    .eq__prop img{width:72px;height:54px;border-radius:8px;object-fit:cover}
    .eq__privacy{display:flex;gap:6px;align-items:center;color:var(--pp-ink-500);font-size:12px;margin:12px 0 0}
    .eq__done{text-align:center;padding:12px 0}
    .eq__done-icon{width:64px;height:64px;border-radius:50%;background:var(--pp-green-50);color:var(--pp-green-600);display:grid;place-items:center;margin:0 auto 12px}
    .eq__done h3{margin-bottom:6px}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EnquiryDialogComponent {
  readonly dialog = inject(EnquiryDialogService);
  private readonly api = inject(PublicApi);
  private readonly notify = inject(NotifyService);
  private readonly auth = inject(AuthService);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly state = this.dialog.state;
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly done = signal<string | null>(null);
  readonly reference = signal('');
  readonly minDate = toLocalInput(new Date(Date.now() + 3_600_000));

  readonly form = this.fb.group({
    name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(120)]],
    phone: ['', [Validators.required, AppValidators.phone]],
    email: ['', [AppValidators.email]],
    date: [''],
    message: ['']
  });

  readonly title = computed(() => ({ enquiry: 'Enquire about this property', visit: 'Schedule a site visit', callback: 'Request a call back' })[this.state().mode]);
  readonly cta = computed(() => ({ enquiry: 'Send Enquiry', visit: 'Request Visit', callback: 'Call Me Back' })[this.state().mode]);
  readonly messagePlaceholder = computed(() => this.state().mode === 'visit' ? 'Anything the agent should know before the visit?' : 'I would like to know more about…');

  constructor() {
    effect(() => {
      const s = this.state();
      if (!s.open) return;
      this.done.set(null);
      this.error.set(null);
      const u = this.auth.user();
      this.form.reset({ name: u?.fullName ?? this.form.value.name ?? '', phone: u?.phone ?? this.form.value.phone ?? '', email: u?.email ?? this.form.value.email ?? '', date: defaultSlot(1, 11), message: '' });
      const date = this.form.controls.date;
      date.setValidators(s.mode === 'visit' ? [Validators.required, AppValidators.future] : []);
      date.updateValueAndValidity();
    });
  }

  img(url: string | null): string { return imageUrl(url, 200); }
  price(p: { price: number; purpose: 'Sale' | 'Rent' }): string { return listingPrice(p); }

  submit(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const s = this.state();
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.error.set(null);
    const base = { name: v.name.trim(), phone: v.phone.trim(), email: v.email.trim() || null };
    const req$ = s.mode === 'visit' && s.property
      ? this.api.visitRequest({ ...base, propertyId: s.property.id, preferredDate: new Date(v.date).toISOString(), message: v.message })
      : this.api.enquiry({ ...base, propertyId: s.property?.id ?? null, message: (s.mode === 'callback' ? '[Call back requested] ' : '') + v.message });
    req$.subscribe({
      next: res => {
        this.busy.set(false);
        this.reference.set(res.reference);
        this.done.set(res.message);
        this.notify.success('Thank you! Your request has been recorded.');
      },
      error: err => {
        this.busy.set(false);
        this.error.set(problemMessage(err) ?? 'Could not send your request. Please try again.');
      }
    });
  }
}
