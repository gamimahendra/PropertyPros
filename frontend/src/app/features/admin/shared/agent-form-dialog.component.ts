import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ModalComponent, FieldErrorComponent } from '../../../shared/components/overlays.component';
import { IconComponent } from '../../../shared/components/icon.component';
import { AgentApi } from '../../../core/services/data.services';
import { NotifyService } from '../../../core/services/ui.services';
import { AgentItem } from '../../../core/models/models';
import { fieldErrors, problemMessage } from '../../../core/utils/errors';
import { AppValidators, applyServerErrors } from '../../../core/utils/validators';
import { readImageAsDataUrl } from '../../../shared/components/image-utils';

@Component({
  selector: 'app-agent-form-dialog',
  imports: [ReactiveFormsModule, ModalComponent, FieldErrorComponent, IconComponent],
  template: `
    <app-modal [open]="visible()" [title]="editId() ? 'Edit Agent' : 'Add Agent'" width="680px" (closed)="visible.set(false)">
      <form [formGroup]="form" (ngSubmit)="save()" id="agent-form" novalidate>
        <div class="photo-row">
          <div class="photo" [style.background-image]="form.controls.photoUrl.value ? 'url(' + form.controls.photoUrl.value + ')' : null">
            @if (!form.controls.photoUrl.value) { <app-icon name="user" [size]="28" /> }
          </div>
          <div>
            <label class="btn btn--outline btn--sm" for="af-photo"><app-icon name="upload" [size]="14" /> Upload photo</label>
            <input id="af-photo" type="file" accept="image/jpeg,image/png,image/webp" class="sr-only" (change)="onPhoto($event)" />
            @if (form.controls.photoUrl.value) { <button type="button" class="link-btn" style="margin-left:10px" (click)="form.controls.photoUrl.setValue(null)">Remove</button> }
            <p class="muted text-xs" style="margin:6px 0 0">JPG/PNG/WebP · resized in the browser before saving.</p>
          </div>
        </div>
        <div class="form-grid">
          <div class="field"><label class="required" for="af-name">Full name</label><input id="af-name" class="input" formControlName="fullName" />
            <app-field-error [control]="form.controls.fullName" label="Name" /></div>
          <div class="field"><label class="required" for="af-des">Designation</label><input id="af-des" class="input" formControlName="designation" placeholder="Property Consultant" />
            <app-field-error [control]="form.controls.designation" label="Designation" /></div>
          <div class="field"><label class="required" for="af-phone">Phone</label><input id="af-phone" class="input" type="tel" formControlName="phone" />
            <app-field-error [control]="form.controls.phone" label="Phone" /></div>
          <div class="field"><label for="af-wa">WhatsApp</label><input id="af-wa" class="input" type="tel" formControlName="whatsApp" />
            <app-field-error [control]="form.controls.whatsApp" label="WhatsApp" /></div>
          <div class="field"><label class="required" for="af-email">Email</label><input id="af-email" class="input" type="email" formControlName="email" />
            <app-field-error [control]="form.controls.email" label="Email" /></div>
          <div class="field"><label class="required" for="af-exp">Experience (years)</label><input id="af-exp" class="input" type="number" formControlName="experienceYears" min="0" max="60" />
            <app-field-error [control]="form.controls.experienceYears" label="Experience" /></div>
          <div class="field"><label for="af-lang">Languages</label><input id="af-lang" class="input" formControlName="languages" placeholder="Gujarati, Hindi, English" /></div>
          <div class="field"><label for="af-spec">Specialisation</label><input id="af-spec" class="input" formControlName="specialization" placeholder="Villas in Shela & Bopal" /></div>
          <div class="field"><label for="af-rera">RERA agent no.</label><input id="af-rera" class="input" formControlName="reraNumber" /></div>
          <div class="field"><label for="af-target">Monthly target (₹)</label><input id="af-target" class="input" type="number" formControlName="monthlyTarget" min="0" /></div>
          <div class="field span-2"><label for="af-bio">Bio</label><textarea id="af-bio" class="textarea" rows="3" formControlName="bio" maxlength="600"></textarea></div>
          <label class="switch span-2"><input type="checkbox" formControlName="isActive" /><span class="track"></span> Active — shown on the website and available for assignment</label>
          @if (editId() && !form.controls.isActive.value) { <div class="form-alert form-alert--warning span-2"><app-icon name="alert" [size]="15" /> Saving as inactive unassigns this agent's open leads, follow-ups, visits and listings and disables their login. To hand the work to another agent, use <strong>Deactivate</strong> on the Agents page instead.</div> }
        </div>
        @if (error()) { <div class="form-alert mt-2" role="alert"><app-icon name="alert" [size]="15" /> {{ error() }}</div> }
      </form>
      <div modal-footer>
        <button type="button" class="btn btn--outline" (click)="visible.set(false)">Cancel</button>
        <button type="submit" form="agent-form" class="btn btn--primary" [disabled]="busy()">{{ busy() ? 'Saving…' : editId() ? 'Save Changes' : 'Add Agent' }}</button>
      </div>
    </app-modal>`,
  styleUrl: './dialogs.scss',
  styles: [`.photo-row{display:flex;gap:16px;align-items:center;margin-bottom:18px}
    .photo{width:72px;height:72px;border-radius:50%;background:var(--pp-ink-100) center/cover;display:grid;place-items:center;color:var(--pp-ink-400);flex:none}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AgentFormDialogComponent {
  private readonly api = inject(AgentApi);
  private readonly notify = inject(NotifyService);
  readonly saved = output<AgentItem>();
  readonly visible = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly editId = signal<number | null>(null);
  private readonly fb = inject(FormBuilder);
  readonly form = this.fb.group({
    fullName: ['', [Validators.required, Validators.minLength(2)]],
    designation: ['Property Consultant', Validators.required],
    phone: ['', [Validators.required, AppValidators.phone]],
    whatsApp: ['', AppValidators.phone],
    email: ['', [Validators.required, AppValidators.email]],
    photoUrl: this.fb.control<string | null>(null),
    bio: [''],
    experienceYears: this.fb.nonNullable.control(1, [Validators.required, Validators.min(0), Validators.max(60)]),
    languages: ['Gujarati, Hindi, English'],
    specialization: [''],
    reraNumber: [''],
    monthlyTarget: this.fb.control<number | null>(null, Validators.min(0)),
    isActive: [true]
  });

  open(id?: number): void {
    this.editId.set(id ?? null);
    this.error.set(null);
    this.busy.set(false);
    this.form.reset({ designation: 'Property Consultant', experienceYears: 1, languages: 'Gujarati, Hindi, English', isActive: true });
    if (id) this.api.getForEdit(id).subscribe(a => this.form.patchValue({ ...a }));
    this.visible.set(true);
  }

  async onPhoto(e: Event): Promise<void> {
    const file = (e.target as HTMLInputElement).files?.[0];
    (e.target as HTMLInputElement).value = '';
    if (!file) return;
    try { this.form.controls.photoUrl.setValue(await readImageAsDataUrl(file, 320, 0.82)); }
    catch (err) { this.notify.error(err instanceof Error ? err.message : 'Could not read the image'); }
  }

  save(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const v = this.form.getRawValue();
    const dto = { ...v, fullName: v.fullName!, designation: v.designation!, phone: v.phone!, email: v.email!, whatsApp: v.whatsApp || null, bio: v.bio || null,
      languages: v.languages || null, specialization: v.specialization || null, reraNumber: v.reraNumber || null, isActive: !!v.isActive };
    this.busy.set(true);
    const id = this.editId();
    (id ? this.api.update(id, dto) : this.api.create(dto)).subscribe({
      next: a => { this.busy.set(false); this.visible.set(false); this.notify.success(id ? 'Agent updated' : 'Agent added'); this.saved.emit(a); },
      error: e => { this.busy.set(false); applyServerErrors(this.form, fieldErrors(e)); this.error.set(problemMessage(e) ?? 'Could not save the agent.'); }
    });
  }
}
