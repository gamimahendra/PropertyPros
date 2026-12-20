import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { IconComponent } from '../../shared/components/icon.component';
import { FieldErrorComponent } from '../../shared/components/overlays.component';
import { AuthService } from '../../core/services/auth.service';
import { NotifyService, SeoService } from '../../core/services/ui.services';
import { problemMessage } from '../../core/utils/errors';
import { AppValidators } from '../../core/utils/validators';
import { HERO_IMAGE } from '../../core/config/media';
import { imageUrl } from '../../core/utils/format';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, RouterLink, IconComponent, FieldErrorComponent],
  template: `
    <div class="login">
      <div class="login__brand" [style.--img]="'url(' + img + ')'">
        <a routerLink="/" class="brand"><img src="assets/img/logo-mark.svg" alt="" width="38" height="38" /><span>Property<b>Pro</b></span></a>
        <div>
          <h1>Manage properties, leads and deals in one place.</h1>
          <p>Dashboard, lead pipeline, site visits, follow-ups and reports — built for real-estate teams.</p>
          <ul>
            <li><app-icon name="check-circle" [size]="18" /> Lead pipeline from enquiry to conversion</li>
            <li><app-icon name="check-circle" [size]="18" /> Site visits & follow-up reminders</li>
            <li><app-icon name="check-circle" [size]="18" /> Role-based screens for admins, agents & sales</li>
          </ul>
        </div>
        <span class="login__foot">© {{ year }} PropertyPro</span>
      </div>

      <div class="login__form-wrap">
        <form class="login__form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <a routerLink="/" class="login__back"><app-icon name="arrow-left" [size]="15" /> Back to website</a>
          <h2>Sign in</h2>
          <p class="muted" style="margin-top:-8px">Staff use the admin portal; customers can save favourite properties.</p>

          <div class="lf">
            <label for="li-email">Email address</label>
            <div class="lf__box" [class.is-invalid]="form.controls.email.invalid && form.controls.email.touched">
              <app-icon name="mail" [size]="17" />
              <input id="li-email" type="email" formControlName="email" autocomplete="username" placeholder="you@propertypro.in" />
            </div>
            <app-field-error [control]="form.controls.email" label="Email" />
          </div>

          <div class="lf">
            <div class="lf__label-row"><label for="li-pw">Password</label><a routerLink="/forgot-password">Forgot password?</a></div>
            <div class="lf__box" [class.is-invalid]="form.controls.password.invalid && form.controls.password.touched">
              <app-icon name="lock" [size]="17" />
              <input id="li-pw" [type]="showPw() ? 'text' : 'password'" formControlName="password" autocomplete="current-password" placeholder="••••••••" />
              <button type="button" class="lf__eye" (click)="showPw.set(!showPw())" [attr.aria-label]="showPw() ? 'Hide password' : 'Show password'"><app-icon name="eye" [size]="17" /></button>
            </div>
            <app-field-error [control]="form.controls.password" label="Password" />
          </div>

          @if (error()) { <div class="form-alert" role="alert"><app-icon name="alert" [size]="16" /> {{ error() }}</div> }

          <button type="submit" class="btn btn--primary btn--lg btn--block" [disabled]="busy()">
            @if (busy()) { Signing in… } @else { <app-icon name="log-in" [size]="17" /> Sign in }
          </button>
          <p class="switch-link">New to PropertyPro? <a routerLink="/register" [queryParams]="returnParams">Create an account</a></p>

          <p class="muted small" style="margin-top:14px">Staff accounts are created by your PropertyPro administrator. The first administrator is set up on the server (see README).</p>
        </form>
      </div>
    </div>`,
  styleUrl: './auth.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class LoginComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly notify = inject(NotifyService);
  readonly img = imageUrl(HERO_IMAGE, 1400);
  readonly year = new Date().getFullYear();
  readonly returnParams = { returnUrl: this.route.snapshot.queryParamMap.get('returnUrl') ?? undefined };
  readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, AppValidators.email]],
    password: ['', [Validators.required]]
  });
  readonly busy = signal(false);
  readonly error = signal<string | null>(this.route.snapshot.queryParamMap.has('expired') ? 'Your session has expired. Please sign in again.' : null);
  readonly showPw = signal(false);

  constructor() { inject(SeoService).set({ title: 'Sign in', noIndex: true }); }

  submit(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    this.busy.set(true);
    this.error.set(null);
    const { email, password } = this.form.getRawValue();
    this.auth.login(email, password).subscribe({
      next: user => {
        this.notify.success(`Welcome back, ${user.fullName.split(' ')[0]}!`);
        const ret = this.route.snapshot.queryParamMap.get('returnUrl');
        if (user.role === 'Customer') this.router.navigateByUrl(ret && !ret.startsWith('/admin') ? ret : '/favourites');
        else this.router.navigateByUrl(ret && ret.startsWith('/admin') ? ret : '/admin/dashboard');
      },
      error: e => { this.busy.set(false); this.error.set(problemMessage(e) ?? 'Sign in failed. Please try again.'); }
    });
  }
}
