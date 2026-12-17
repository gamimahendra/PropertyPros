import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { IconComponent } from '../../shared/components/icon.component';
import { FieldErrorComponent } from '../../shared/components/overlays.component';
import { AuthService } from '../../core/services/auth.service';
import { NotifyService, SeoService } from '../../core/services/ui.services';
import { fieldErrors, problemMessage } from '../../core/utils/errors';
import { AppValidators, applyServerErrors } from '../../core/utils/validators';
import { HERO_IMAGE } from '../../core/config/media';
import { imageUrl } from '../../core/utils/format';

@Component({
  selector: 'app-register',
  imports: [ReactiveFormsModule, RouterLink, IconComponent, FieldErrorComponent],
  template: `
    <div class="login">
      <div class="login__brand" [style.--img]="'url(' + img + ')'">
        <a routerLink="/" class="brand"><img src="assets/img/logo-mark.svg" alt="" width="38" height="38" /><span>Property<b>Pro</b></span></a>
        <div>
          <h1>Your property search, organised.</h1>
          <p>Create a free account to keep your shortlist and enquiries together.</p>
          <ul>
            <li><app-icon name="heart" [size]="18" /> Save favourite properties</li>
            <li><app-icon name="compare" [size]="18" /> Compare up to three homes side by side</li>
            <li><app-icon name="calendar-check" [size]="18" /> Request site visits with your details pre-filled</li>
          </ul>
        </div>
        <span class="login__foot">© {{ year }} PropertyPro</span>
      </div>

      <div class="login__form-wrap">
        <form class="login__form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <a routerLink="/" class="login__back"><app-icon name="arrow-left" [size]="15" /> Back to website</a>
          <h2>Create account</h2>
          <p class="muted" style="margin-top:-8px">It takes less than a minute.</p>

          <div class="lf">
            <label for="rg-name">Full name</label>
            <div class="lf__box" [class.is-invalid]="bad('fullName')"><app-icon name="user" [size]="17" />
              <input id="rg-name" formControlName="fullName" autocomplete="name" placeholder="e.g. Kavya Shah" /></div>
            <app-field-error [control]="form.controls.fullName" label="Full name" />
          </div>
          <div class="two">
            <div class="lf">
              <label for="rg-email">Email</label>
              <div class="lf__box" [class.is-invalid]="bad('email')"><app-icon name="mail" [size]="17" />
                <input id="rg-email" type="email" formControlName="email" autocomplete="email" placeholder="you@example.com" /></div>
              <app-field-error [control]="form.controls.email" label="Email" />
            </div>
            <div class="lf">
              <label for="rg-phone">Mobile</label>
              <div class="lf__box" [class.is-invalid]="bad('phone')"><app-icon name="phone" [size]="17" />
                <input id="rg-phone" type="tel" formControlName="phone" autocomplete="tel" placeholder="+91 98765 43210" /></div>
              <app-field-error [control]="form.controls.phone" label="Mobile" />
            </div>
          </div>
          <div class="lf">
            <label for="rg-pw">Password</label>
            <div class="lf__box" [class.is-invalid]="bad('password')"><app-icon name="lock" [size]="17" />
              <input id="rg-pw" [type]="showPw() ? 'text' : 'password'" formControlName="password" autocomplete="new-password" placeholder="At least 8 characters" />
              <button type="button" class="lf__eye" (click)="showPw.set(!showPw())" [attr.aria-label]="showPw() ? 'Hide password' : 'Show password'"><app-icon name="eye" [size]="17" /></button></div>
            <div class="strength" aria-hidden="true">@for (i of [1, 2, 3]; track i) { <span [class]="strength() >= i ? 'on' + strength() : ''"></span> }</div>
            <span class="hint">Use upper-case, lower-case and a number.</span>
            <app-field-error [control]="form.controls.password" label="Password" />
          </div>
          <div class="lf">
            <label for="rg-confirm">Confirm password</label>
            <div class="lf__box" [class.is-invalid]="bad('confirm')"><app-icon name="lock" [size]="17" />
              <input id="rg-confirm" [type]="showPw() ? 'text' : 'password'" formControlName="confirm" autocomplete="new-password" /></div>
            <app-field-error [control]="form.controls.confirm" label="Confirm password" />
          </div>
          <label class="check"><input type="checkbox" formControlName="terms" /> I agree to be contacted about properties I enquire about.</label>
          @if (form.controls.terms.touched && form.controls.terms.invalid) { <span class="error" style="color:var(--pp-red-600);font-size:12px;margin-top:-10px">Please accept to continue</span> }

          @if (error()) { <div class="form-alert" role="alert"><app-icon name="alert" [size]="16" /> {{ error() }}</div> }

          <button type="submit" class="btn btn--primary btn--lg btn--block" [disabled]="busy()">
            @if (busy()) { Creating account… } @else { <app-icon name="user-plus" [size]="17" /> Create account }
          </button>
          <p class="switch-link">Already registered? <a routerLink="/login">Sign in</a></p>
        </form>
      </div>
    </div>`,
  styleUrl: './auth.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class RegisterComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly notify = inject(NotifyService);
  readonly img = imageUrl(HERO_IMAGE, 1400);
  readonly year = new Date().getFullYear();
  readonly form = inject(FormBuilder).nonNullable.group({
    fullName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(80)]],
    email: ['', [Validators.required, AppValidators.email]],
    phone: ['', [Validators.required, AppValidators.phone]],
    password: ['', [Validators.required, AppValidators.password]],
    confirm: ['', [Validators.required]],
    terms: [false, Validators.requiredTrue]
  }, { validators: AppValidators.match('password', 'confirm') });
  private readonly pw = toSignal(this.form.controls.password.valueChanges, { initialValue: '' });
  readonly strength = computed(() => {
    const v = this.pw();
    if (!v) return 0;
    const score = [/[a-z]/, /[A-Z]/, /\d/, /[^\w]/].filter(r => r.test(v)).length + (v.length >= 10 ? 1 : 0);
    return v.length < 8 ? 1 : score >= 4 ? 3 : 2;
  });
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly showPw = signal(false);

  constructor() { inject(SeoService).set({ title: 'Create account', noIndex: true }); }

  bad(name: keyof typeof this.form.controls): boolean { const c = this.form.controls[name]; return c.invalid && c.touched; }

  submit(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    this.busy.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    this.auth.register({ fullName: v.fullName, email: v.email, phone: v.phone, password: v.password }).subscribe({
      next: u => {
        this.notify.success(`Welcome to PropertyPro, ${u.fullName.split(' ')[0]}!`);
        const ret = this.route.snapshot.queryParamMap.get('returnUrl');
        this.router.navigateByUrl(ret && !ret.startsWith('/admin') ? ret : '/favourites');
      },
      error: e => { this.busy.set(false); applyServerErrors(this.form, fieldErrors(e)); this.error.set(problemMessage(e) ?? 'Could not create your account.'); }
    });
  }
}
