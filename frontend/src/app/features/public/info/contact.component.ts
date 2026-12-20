import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { FieldErrorComponent } from '../../../shared/components/overlays.component';
import { AppValidators, applyServerErrors } from '../../../core/utils/validators';
import { fieldErrors } from '../../../core/utils/errors';
import { IconComponent } from '../../../shared/components/icon.component';
import { MapViewComponent } from '../../../shared/components/map-view.component';
import { PublicApi } from '../../../core/services/data.services';
import { NotifyService, SeoService } from '../../../core/services/ui.services';
import { problemMessage } from '../../../core/utils/errors';
import { COMPANY } from '../../../core/config/company';
import { telLink, whatsappLink } from '../../../core/utils/format';

@Component({
  selector: 'app-contact',
  imports: [RouterLink, ReactiveFormsModule, FieldErrorComponent, IconComponent, MapViewComponent],
  template: `
    <section class="page-hero">
      <div class="container">
        <nav class="crumbs"><a routerLink="/">Home</a><app-icon name="chevron-right" [size]="12" /><span>Contact</span></nav>
        <h1>Contact Us</h1>
        <p>Questions about a property, home loans or selling? Our team usually responds within one business hour.</p>
      </div>
    </section>
    <div class="container sec">
      <div class="contact">
        <div class="card form-card">
          @if (done()) {
            <div class="success-box"><div class="ic"><app-icon name="check" [size]="30" /></div><h3>Message sent</h3><p class="muted">{{ done() }}</p>
              <button type="button" class="btn btn--outline btn--sm" (click)="reset()">Send another message</button></div>
          } @else {
            <h2 style="margin-bottom:6px">Send us a message</h2>
            <p class="muted text-sm" style="margin-bottom:20px">Fields marked * are required.</p>
            <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
              <div class="form-grid">
                <div class="field"><label class="required" for="c-name">Full name</label>
                  <input id="c-name" class="input" formControlName="name" placeholder="Your name" autocomplete="name" />
                  <app-field-error [control]="form.controls.name" label="Name" /></div>
                <div class="field"><label class="required" for="c-phone">Mobile number</label>
                  <input id="c-phone" class="input" type="tel" formControlName="phone" placeholder="+91 98765 43210" autocomplete="tel" />
                  <app-field-error [control]="form.controls.phone" label="Mobile number" /></div>
                <div class="field"><label for="c-email">Email</label>
                  <input id="c-email" class="input" type="email" formControlName="email" placeholder="you@example.com" autocomplete="email" />
                  <app-field-error [control]="form.controls.email" label="Email" /></div>
                <div class="field"><label class="required" for="c-subject">Subject</label>
                  <select id="c-subject" class="select" formControlName="subject">
                    <option value="" disabled>Choose a topic</option>
                    @for (s of subjects; track s) { <option [value]="s">{{ s }}</option> }
                  </select>
                  <app-field-error [control]="form.controls.subject" label="Subject" /></div>
                <div class="field span-2"><label class="required" for="c-msg">Message</label>
                  <textarea id="c-msg" class="textarea" formControlName="message" rows="5" placeholder="How can we help?" maxlength="2000"></textarea>
                  <span class="hint">{{ form.controls.message.value.length }}/2000</span>
                  <app-field-error [control]="form.controls.message" label="Message" /></div>
              </div>
              @if (error()) { <p class="form-alert mt-2"><app-icon name="alert" [size]="15" /> {{ error() }}</p> }
              <div class="row mt-2" style="gap:12px;flex-wrap:wrap;align-items:center">
                <button type="submit" class="btn btn--accent btn--lg" [disabled]="busy()">{{ busy() ? 'Sending…' : 'Send Message' }}</button>
              </div>
            </form>
          }
        </div>
        <div class="contact__side">
          <div class="card card--pad stack">
            <a class="ci" [href]="tel"><span><app-icon name="phone" [size]="18" /></span><div><strong>Call us</strong><small>{{ company.phone }}</small></div></a>
            <a class="ci" [href]="wa" target="_blank" rel="noopener"><span class="ci--wa"><app-icon name="whatsapp" [size]="18" /></span><div><strong>WhatsApp</strong><small>Chat with an advisor</small></div></a>
            <a class="ci" [href]="'mailto:' + company.email"><span><app-icon name="mail" [size]="18" /></span><div><strong>Email</strong><small>{{ company.email }}</small></div></a>
            <div class="ci"><span><app-icon name="map-pin" [size]="18" /></span><div><strong>Office</strong><small>{{ company.address }}</small></div></div>
            <div class="ci"><span><app-icon name="clock" [size]="18" /></span><div><strong>Hours</strong><small>{{ company.hours }}</small></div></div>
          </div>
          <div class="card contact__map"><app-map-view [homeMarker]="[company.latitude, company.longitude]" [zoom]="15" [fitToMarkers]="false" height="240px" /></div>
        </div>
      </div>
    </div>`,
  styleUrl: './info-pages.scss',
  styles: [`
    .contact{display:grid;grid-template-columns:1.4fr 1fr;gap:24px;align-items:start}
    @media (max-width:900px){.contact{grid-template-columns:1fr}}
    .ci{display:flex;gap:12px;align-items:flex-start;color:var(--pp-ink-800)}
    .ci span{width:40px;height:40px;border-radius:10px;background:var(--pp-blue-50);color:var(--pp-blue-600);display:grid;place-items:center;flex:none}
    .ci .ci--wa{background:var(--pp-green-50);color:var(--pp-green-600)}
    .ci strong{display:block;font-size:var(--pp-text-sm)}.ci small{color:var(--pp-ink-500)}
    .contact__side{display:flex;flex-direction:column;gap:20px}.contact__map{overflow:hidden}
    .err-box{display:flex;gap:8px;align-items:center;color:var(--pp-red-600);background:var(--pp-red-50);padding:10px 12px;border-radius:8px;margin:16px 0 0;font-size:var(--pp-text-sm)}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ContactComponent {
  private readonly api = inject(PublicApi);
  private readonly notify = inject(NotifyService);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly company = COMPANY;
  readonly tel = telLink(COMPANY.phone);
  readonly wa = whatsappLink(COMPANY.whatsapp, 'Hi PropertyPro, I have a question.');
  readonly subjects = ['Buying a property', 'Renting a property', 'Selling my property', 'Commercial leasing', 'Home loan assistance', 'Partnership', 'Other'];
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly done = signal<string | null>(null);
  readonly form = this.fb.group({
    name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(120)]],
    phone: ['', [Validators.required, AppValidators.phone]],
    email: ['', [AppValidators.email]],
    subject: ['', Validators.required],
    message: ['', [Validators.required, Validators.minLength(10), Validators.maxLength(2000)]]
  });

  constructor() {
    inject(SeoService).set({ title: 'Contact Us', description: `Call ${COMPANY.phone}, WhatsApp or visit our Prahlad Nagar office. PropertyPro — real estate experts in Ahmedabad.`, url: '/contact' });
  }

  submit(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    this.busy.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    this.api.contact({ ...v, email: v.email || null }).subscribe({
      next: r => { this.busy.set(false); this.done.set(r.message); this.notify.success('Message sent'); },
      error: e => { this.busy.set(false); applyServerErrors(this.form, fieldErrors(e)); this.error.set(problemMessage(e) ?? 'Could not send your message. Please try again.'); }
    });
  }

  reset(): void {
    this.form.reset();
    this.done.set(null);
  }
}
