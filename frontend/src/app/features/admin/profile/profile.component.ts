import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { IconComponent } from '../../../shared/components/icon.component';
import { AvatarComponent, PageHeaderComponent } from '../../../shared/components/ui.components';
import { FieldErrorComponent } from '../../../shared/components/overlays.component';
import { AuthService } from '../../../core/services/auth.service';
import { NotifyService, SeoService } from '../../../core/services/ui.services';
import { fieldErrors, problemMessage } from '../../../core/utils/errors';
import { AppValidators, applyServerErrors } from '../../../core/utils/validators';

@Component({
  selector: 'app-profile',
  imports: [RouterLink, ReactiveFormsModule, IconComponent, AvatarComponent, PageHeaderComponent, FieldErrorComponent],
  template: `
    <div class="admin-page">
      <app-page-header title="My Profile" subtitle="Your contact details and password." />
      <div class="prof-head panel">
        <app-avatar [name]="auth.user()?.fullName ?? ''" size="xl" />
        <div>
          <h2>{{ auth.user()?.fullName }}</h2>
          <div class="muted">{{ auth.user()?.email }}</div>
          <div class="row mt-1" style="gap:8px"><span class="badge badge--navy badge--pill">{{ auth.user()?.role }}</span>
            @if (auth.user()?.agentId) { <a class="link-btn" [routerLink]="['/admin/agents', auth.user()?.agentId]">View my agent profile <app-icon name="arrow-right" [size]="13" /></a> }</div>
        </div>
      </div>

      <div class="grid-2">
        <section class="panel">
          <div class="panel__head"><h3>Personal details</h3></div>
          <form class="panel__body" [formGroup]="info" (ngSubmit)="saveInfo()" novalidate>
            <div class="form-grid" style="grid-template-columns:1fr">
              <div class="field"><label class="required" for="pr-name">Full name</label><input id="pr-name" class="input" formControlName="fullName" autocomplete="name" />
                <app-field-error [control]="info.controls.fullName" label="Name" /></div>
              <div class="field"><label for="pr-email">Email (sign-in)</label><input id="pr-email" class="input" [value]="auth.user()?.email" disabled />
                <span class="hint">Contact an administrator to change your sign-in email.</span></div>
              <div class="field"><label for="pr-phone">Phone</label><input id="pr-phone" class="input" type="tel" formControlName="phone" autocomplete="tel" />
                <app-field-error [control]="info.controls.phone" label="Phone" /></div>
            </div>
            <button type="submit" class="btn btn--primary mt-2" [disabled]="busyInfo() || info.pristine">{{ busyInfo() ? 'Saving…' : 'Save details' }}</button>
          </form>
        </section>

        <section class="panel">
          <div class="panel__head"><h3>Change password</h3></div>
          <form class="panel__body" [formGroup]="pw" (ngSubmit)="savePw()" novalidate>
            <div class="form-grid" style="grid-template-columns:1fr">
              <div class="field"><label class="required" for="pr-cur">Current password</label><input id="pr-cur" class="input" type="password" formControlName="currentPassword" autocomplete="current-password" />
                <app-field-error [control]="pw.controls.currentPassword" label="Current password" /></div>
              <div class="field"><label class="required" for="pr-new">New password</label><input id="pr-new" class="input" type="password" formControlName="newPassword" autocomplete="new-password" />
                <app-field-error [control]="pw.controls.newPassword" label="New password" /></div>
              <div class="field"><label class="required" for="pr-conf">Confirm new password</label><input id="pr-conf" class="input" type="password" formControlName="confirm" autocomplete="new-password" />
                <app-field-error [control]="pw.controls.confirm" label="Confirmation" /></div>
            </div>
            @if (pwError()) { <div class="form-alert mt-2"><app-icon name="alert" [size]="15" /> {{ pwError() }}</div> }
            <div class="row mt-2" style="gap:10px;flex-wrap:wrap;align-items:center">
              <button type="submit" class="btn btn--primary" [disabled]="busyPw()"><app-icon name="lock" [size]="15" /> {{ busyPw() ? 'Updating…' : 'Update password' }}</button>
              <span class="demo-tag">Stored on the server as a salted hash</span>
            </div>
          </form>
        </section>
      </div>
    </div>`,
  styles: [`.prof-head{display:flex;gap:18px;align-items:center;padding:20px;margin-bottom:20px}.prof-head h2{font-size:1.35rem}.prof-head>div{min-width:0;overflow-wrap:anywhere}@media (max-width:480px){.prof-head{padding:16px;gap:14px}}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ProfileComponent {
  readonly auth = inject(AuthService);
  private readonly notify = inject(NotifyService);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly busyInfo = signal(false);
  readonly busyPw = signal(false);
  readonly pwError = signal<string | null>(null);
  readonly info = this.fb.group({
    fullName: [this.auth.user()?.fullName ?? '', [Validators.required, Validators.minLength(2)]],
    phone: [this.auth.user()?.phone ?? '', AppValidators.phone]
  });
  readonly pw = this.fb.group({
    currentPassword: ['', Validators.required],
    newPassword: ['', [Validators.required, AppValidators.password]],
    confirm: ['', Validators.required]
  }, { validators: AppValidators.match('newPassword', 'confirm') });

  constructor() { inject(SeoService).set({ title: 'My Profile', noIndex: true }); }

  saveInfo(): void {
    if (this.info.invalid) { this.info.markAllAsTouched(); return; }
    this.busyInfo.set(true);
    const v = this.info.getRawValue();
    this.auth.updateProfile({ fullName: v.fullName, phone: v.phone || null }).subscribe({
      next: () => { this.busyInfo.set(false); this.info.markAsPristine(); this.notify.success('Profile updated'); },
      error: e => { this.busyInfo.set(false); this.notify.error(problemMessage(e) ?? 'Could not save'); }
    });
  }

  savePw(): void {
    if (this.pw.invalid) { this.pw.markAllAsTouched(); return; }
    this.busyPw.set(true);
    this.pwError.set(null);
    const v = this.pw.getRawValue();
    this.auth.changePassword(v.currentPassword, v.newPassword).subscribe({
      next: () => { this.busyPw.set(false); this.pw.reset(); this.notify.success('Password updated. Other devices have been signed out.'); },
      error: e => { this.busyPw.set(false); applyServerErrors(this.pw, fieldErrors(e)); this.pwError.set(problemMessage(e) ?? 'Could not update password'); }
    });
  }
}
