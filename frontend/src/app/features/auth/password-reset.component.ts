import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { IconComponent } from '../../shared/components/icon.component';
import { FieldErrorComponent } from '../../shared/components/overlays.component';
import { AuthService } from '../../core/services/auth.service';
import { NotifyService, SeoService } from '../../core/services/ui.services';
import { problemMessage } from '../../core/utils/errors';
import { AppValidators } from '../../core/utils/validators';

/**
 * Self-service password reset.
 * /forgot-password asks for the email and sends a link; /reset-password?token=… sets the new password.
 * The API answers the same way whether or not the account exists, and links expire after 30 minutes.
 */
@Component({
  selector: 'app-password-reset',
  imports: [ReactiveFormsModule, RouterLink, IconComponent, FieldErrorComponent],
  template: `
    <div class="login login--single">
      <div class="login__form-wrap">
        @if (mode === 'forgot') {
          <form class="login__form" [formGroup]="ask" (ngSubmit)="send()" novalidate>
            <a routerLink="/login" class="login__back"><app-icon name="arrow-left" [size]="15" /> Back to sign in</a>
            <h2>Forgot password</h2>
            @if (sent()) {
              <div class="form-ok" role="status"><app-icon name="check-circle" [size]="18" /> {{ sent() }}</div>
              <p class="muted small">Didn't get it? Check your spam folder, or ask your PropertyPro administrator to reset your password.</p>
            } @else {
              <p class="muted" style="margin-top:-8px">Enter your account email and we'll send you a link to choose a new password.</p>
              <div class="lf">
                <label for="fp-email">Email address</label>
                <div class="lf__box" [class.is-invalid]="ask.controls.email.invalid && ask.controls.email.touched">
                  <app-icon name="mail" [size]="17" />
                  <input id="fp-email" type="email" formControlName="email" autocomplete="username" placeholder="you@propertypro.in" />
                </div>
                <app-field-error [control]="ask.controls.email" label="Email" />
              </div>
              @if (error()) { <div class="form-alert" role="alert"><app-icon name="alert" [size]="16" /> {{ error() }}</div> }
              <button type="submit" class="btn btn--primary btn--lg btn--block" [disabled]="busy()">{{ busy() ? 'Sending…' : 'Send reset link' }}</button>
            }
          </form>
        } @else {
          <form class="login__form" [formGroup]="reset" (ngSubmit)="save()" novalidate>
            <a routerLink="/login" class="login__back"><app-icon name="arrow-left" [size]="15" /> Back to sign in</a>
            <h2>Choose a new password</h2>
            @if (!token) {
              <div class="form-alert" role="alert"><app-icon name="alert" [size]="16" /> This reset link is incomplete. Request a new one.</div>
              <a routerLink="/forgot-password" class="btn btn--outline btn--block">Request a new link</a>
            } @else {
              <p class="muted" style="margin-top:-8px">At least 8 characters with upper- and lower-case letters and a number. You will be signed out everywhere else.</p>
              <div class="lf">
                <label for="rp-pw">New password</label>
                <div class="lf__box" [class.is-invalid]="reset.controls.password.invalid && reset.controls.password.touched">
                  <app-icon name="lock" [size]="17" />
                  <input id="rp-pw" [type]="showPw() ? 'text' : 'password'" formControlName="password" autocomplete="new-password" />
                  <button type="button" class="lf__eye" (click)="showPw.set(!showPw())" [attr.aria-label]="showPw() ? 'Hide password' : 'Show password'"><app-icon name="eye" [size]="17" /></button>
                </div>
                <app-field-error [control]="reset.controls.password" label="Password" />
              </div>
              <div class="lf">
                <label for="rp-confirm">Confirm new password</label>
                <div class="lf__box" [class.is-invalid]="reset.controls.confirm.invalid && reset.controls.confirm.touched">
                  <app-icon name="lock" [size]="17" />
                  <input id="rp-confirm" [type]="showPw() ? 'text' : 'password'" formControlName="confirm" autocomplete="new-password" />
                </div>
                <app-field-error [control]="reset.controls.confirm" label="Confirm password" />
              </div>
              @if (error()) {
                <div class="form-alert" role="alert"><app-icon name="alert" [size]="16" /> {{ error() }}</div>
                <a routerLink="/forgot-password" class="small">Request a new link</a>
              }
              <button type="submit" class="btn btn--primary btn--lg btn--block" [disabled]="busy()">{{ busy() ? 'Saving…' : 'Save new password' }}</button>
            }
          </form>
        }
      </div>
    </div>`,
  styleUrl: './auth.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PasswordResetComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly notify = inject(NotifyService);
  private readonly route = inject(ActivatedRoute);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly mode: 'forgot' | 'reset' = this.route.snapshot.data['mode'] === 'reset' ? 'reset' : 'forgot';
  readonly token = this.route.snapshot.queryParamMap.get('token') ?? '';
  readonly ask = this.fb.group({ email: ['', [Validators.required, AppValidators.email]] });
  readonly reset = this.fb.group({
    password: ['', [Validators.required, AppValidators.password]],
    confirm: ['', [Validators.required]]
  }, { validators: AppValidators.match('password', 'confirm') });
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly sent = signal<string | null>(null);
  readonly showPw = signal(false);

  constructor() { inject(SeoService).set({ title: this.mode === 'forgot' ? 'Forgot password' : 'Reset password', noIndex: true }); }

  send(): void {
    if (this.ask.invalid) { this.ask.markAllAsTouched(); return; }
    this.busy.set(true);
    this.error.set(null);
    this.auth.forgotPassword(this.ask.getRawValue().email).subscribe({
      next: r => { this.busy.set(false); this.sent.set(r.message); },
      error: e => { this.busy.set(false); this.error.set(problemMessage(e) ?? 'Could not send the link. Please try again.'); }
    });
  }

  save(): void {
    if (this.reset.invalid) { this.reset.markAllAsTouched(); return; }
    this.busy.set(true);
    this.error.set(null);
    this.auth.resetPassword(this.token, this.reset.getRawValue().password).subscribe({
      next: () => { this.notify.success('Password changed. Sign in with your new password.'); this.router.navigate(['/login']); },
      error: e => { this.busy.set(false); this.error.set(problemMessage(e) ?? 'Could not reset the password.'); }
    });
  }
}
