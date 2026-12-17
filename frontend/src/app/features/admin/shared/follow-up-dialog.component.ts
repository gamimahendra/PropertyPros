import { ChangeDetectionStrategy, Component, computed, inject, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ModalComponent, FieldErrorComponent } from '../../../shared/components/overlays.component';
import { PickerComponent } from '../../../shared/components/picker.component';
import { IconComponent } from '../../../shared/components/icon.component';
import { AdminApi, CustomerApi, FollowUpApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { NotifyService } from '../../../core/services/ui.services';
import { FollowUp, FollowUpLink, FollowUpType, LeadPriority, LeadStatus, LookupItem, PickerItem } from '../../../core/models/models';
import { fieldErrors, problemMessage } from '../../../core/utils/errors';
import { AppValidators, applyServerErrors, toLocalInput } from '../../../core/utils/validators';
import { OPTS, defaultFollowUpDate } from './admin-helpers';

type Mode = 'create' | 'edit' | 'complete' | 'reschedule';

/** One dialog for the follow-up life-cycle: schedule / edit → complete (with outcome & next step) or reschedule. Reminders are in-app only. */
@Component({
  selector: 'app-follow-up-dialog',
  imports: [ReactiveFormsModule, ModalComponent, FieldErrorComponent, PickerComponent, IconComponent],
  template: `
    <app-modal [open]="visible()" [title]="title()" [subtitle]="subtitle()" width="560px" (closed)="visible.set(false)">
      <form [formGroup]="form" (ngSubmit)="save()" id="fu-form" novalidate>
        @switch (view()) {
          @case ('form') {
            <div class="form-grid">
              @if (!fixedLead() && mode() === 'create') {
                <div class="field span-2"><span class="label">Link to</span>
                  <div class="choice-grid" role="radiogroup" aria-label="Link follow-up to">
                    <button type="button" class="choice" role="radio" [attr.aria-checked]="link() === 'lead'" [class.is-on]="link() === 'lead'" (click)="setLink('lead')">Lead</button>
                    <button type="button" class="choice" role="radio" [attr.aria-checked]="link() === 'customer'" [class.is-on]="link() === 'customer'" (click)="setLink('customer')">Customer</button>
                  </div></div>
                @if (link() === 'lead') {
                  <div class="field span-2"><label class="required" for="fu-lead">Lead</label>
                    <app-picker inputId="fu-lead" formControlName="leadId" [items]="leads()" placeholder="Search lead code or customer…" />
                    <app-field-error [control]="form.controls.leadId" label="Lead" /></div>
                } @else {
                  <div class="field span-2"><label class="required" for="fu-cust">Customer</label>
                    <app-picker inputId="fu-cust" formControlName="customerId" [items]="customers()" placeholder="Search customer name or phone…" />
                    <app-field-error [control]="form.controls.customerId" label="Customer" /></div>
                }
              }
              <div class="field span-2"><label for="fu-title">Title</label>
                <input id="fu-title" class="input" formControlName="title" maxlength="120" placeholder="e.g. Share revised quote" />
                <span class="hint">Leave empty to use “{{ form.controls.type.value }} + customer name”.</span>
                <app-field-error [control]="form.controls.title" label="Title" /></div>
              <div class="field span-2"><span class="label">Type</span>
                <div class="choice-grid" role="radiogroup" aria-label="Follow-up type">
                  @for (t of opts.followUpType; track t.id) {
                    <button type="button" class="choice" role="radio" [attr.aria-checked]="form.controls.type.value === t.id" [class.is-on]="form.controls.type.value === t.id" (click)="form.controls.type.setValue(t.id)">{{ t.name }}</button>
                  }
                </div></div>
              <div class="field"><label class="required" for="fu-due">Due date & time</label>
                <input id="fu-due" class="input" type="datetime-local" formControlName="dueDate" />
                <app-field-error [control]="form.controls.dueDate" label="Due date" /></div>
              <div class="field"><label for="fu-prio">Priority</label>
                <select id="fu-prio" class="select" formControlName="priority">@for (o of opts.priority; track o.id) { <option [ngValue]="o.id">{{ o.name }}</option> }</select></div>
              @if (!auth.hasRole('Agent')) {
                <div class="field span-2"><label for="fu-agent">Assigned agent</label>
                  <select id="fu-agent" class="select" formControlName="assignedAgentId"><option [ngValue]="null">Same as lead / customer</option>
                    @for (a of agents(); track a.id) { <option [ngValue]="a.id">{{ a.name }}</option> }</select></div>
              }
              <div class="field span-2"><label for="fu-notes">Notes</label>
                <textarea id="fu-notes" class="textarea" rows="3" formControlName="notes" maxlength="500"></textarea></div>
              <p class="muted text-xs span-2" style="margin:0">Reminder appears in the admin bell and dashboard only — no email, SMS or push notification is sent.</p>
            </div>
          }
          @case ('complete') {
            <div class="form-grid">
              <div class="field span-2"><label class="required" for="fu-out">Outcome</label>
                <textarea id="fu-out" class="textarea" rows="3" formControlName="outcome" maxlength="500" placeholder="e.g. Spoke to customer — wants a visit on Saturday morning"></textarea>
                <app-field-error [control]="form.controls.outcome" label="Outcome" /></div>
              <div class="field span-2"><label for="fu-status">Update lead stage</label>
                <select id="fu-status" class="select" formControlName="newLeadStatus">
                  <option [ngValue]="null">Keep current stage{{ current()?.leadStatus ? ' (' + current()!.leadStatus + ')' : '' }}</option>
                  @for (o of opts.leadStatusOpen; track o.id) { <option [ngValue]="o.id">{{ o.name }}</option> }
                </select></div>
              <label class="check span-2"><input type="checkbox" formControlName="scheduleNext" /> Schedule the next follow-up</label>
              @if (form.controls.scheduleNext.value) {
                <div class="field"><label for="fu-ntype">Next type</label>
                  <select id="fu-ntype" class="select" formControlName="type">@for (t of opts.followUpType; track t.id) { <option [ngValue]="t.id">{{ t.name }}</option> }</select></div>
                <div class="field"><label class="required" for="fu-ndue">Next due</label>
                  <input id="fu-ndue" class="input" type="datetime-local" formControlName="dueDate" />
                  <app-field-error [control]="form.controls.dueDate" label="Due date" /></div>
              }
            </div>
          }
          @case ('reschedule') {
            <div class="form-grid">
              <div class="field span-2"><label class="required" for="fu-rdue">New date & time</label>
                <input id="fu-rdue" class="input" type="datetime-local" formControlName="dueDate" />
                <app-field-error [control]="form.controls.dueDate" label="Date" />
                <div class="choice-grid mt-1">
                  @for (q of quick; track q.label) { <button type="button" class="choice" (click)="quickSet(q.hours)">{{ q.label }}</button> }
                </div></div>
              <div class="field span-2"><label for="fu-reason">Reason</label>
                <input id="fu-reason" class="input" formControlName="reason" placeholder="e.g. Customer travelling, asked to call Monday" maxlength="200" /></div>
            </div>
          }
        }
        @if (error()) { <div class="form-alert mt-2" role="alert"><app-icon name="alert" [size]="15" /> {{ error() }}</div> }
      </form>
      <div modal-footer>
        <button type="button" class="btn btn--outline" (click)="visible.set(false)">Cancel</button>
        <button type="submit" form="fu-form" class="btn" [class.btn--success]="mode() === 'complete'" [class.btn--primary]="mode() !== 'complete'" [disabled]="busy()">
          {{ busy() ? 'Saving…' : mode() === 'complete' ? 'Mark Complete' : mode() === 'reschedule' ? 'Reschedule' : mode() === 'edit' ? 'Save Changes' : 'Schedule' }}
        </button>
      </div>
    </app-modal>`,
  styleUrl: './dialogs.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class FollowUpDialogComponent {
  private readonly api = inject(FollowUpApi);
  private readonly admin = inject(AdminApi);
  private readonly customersApi = inject(CustomerApi);
  private readonly notify = inject(NotifyService);
  readonly auth = inject(AuthService);
  private readonly fb = inject(FormBuilder);
  readonly saved = output<void>();
  readonly opts = OPTS;

  readonly visible = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly mode = signal<Mode>('create');
  readonly current = signal<FollowUp | null>(null);
  readonly fixedLead = signal<{ id: number; label: string } | null>(null);
  readonly leads = signal<PickerItem[]>([]);
  readonly customers = signal<PickerItem[]>([]);
  readonly agents = signal<LookupItem[]>([]);
  readonly link = signal<FollowUpLink>('lead');
  readonly quick = [{ label: 'In 2 hours', hours: 2 }, { label: 'Tomorrow', hours: 24 }, { label: 'In 3 days', hours: 72 }, { label: 'Next week', hours: 168 }];

  readonly view = computed(() => (this.mode() === 'create' || this.mode() === 'edit' ? 'form' : this.mode()));
  readonly title = computed(() => ({ create: 'Schedule Follow-up', edit: 'Edit Follow-up', complete: 'Complete Follow-up', reschedule: 'Reschedule Follow-up' })[this.mode()]);
  readonly subtitle = computed(() => {
    const f = this.current();
    if (f) return `${f.title} · ${f.customerName}${f.leadCode ? ' · ' + f.leadCode : ''}`;
    return this.fixedLead()?.label ?? null;
  });

  readonly form = this.fb.group({
    leadId: this.fb.control<number | null>(null),
    customerId: this.fb.control<number | null>(null),
    title: ['', Validators.maxLength(120)],
    priority: this.fb.nonNullable.control<LeadPriority>('Medium'),
    assignedAgentId: this.fb.control<number | null>(null),
    type: this.fb.nonNullable.control<FollowUpType>('Call'),
    dueDate: [''],
    notes: [''],
    outcome: [''],
    newLeadStatus: this.fb.control<LeadStatus | null>(null),
    scheduleNext: [true],
    reason: ['']
  });

  constructor() {
    this.form.controls.scheduleNext.valueChanges.pipe(takeUntilDestroyed()).subscribe(on => {
      if (this.mode() !== 'complete') return;
      this.form.controls.dueDate.setValidators(on ? [Validators.required, AppValidators.future] : null);
      this.form.controls.dueDate.updateValueAndValidity();
    });
  }

  /** Schedule a new follow-up — for a fixed lead, a fixed customer, or let the user pick either. */
  openCreate(lead?: { id: number; leadCode: string | null; customerName: string; priority?: LeadPriority }, type: FollowUpType = 'Call', customer?: { id: number; fullName: string }): void {
    this.setup('create', null);
    this.loadAgents();
    this.fixedLead.set(lead ? { id: lead.id, label: `${lead.leadCode ?? 'Lead'} · ${lead.customerName}` } : customer ? { id: -customer.id, label: `Customer · ${customer.fullName}` } : null);
    if (!lead && !customer) {
      this.admin.leadPicker().subscribe(l => this.leads.set(l));
      this.customersApi.picker().subscribe(c => this.customers.set(c));
    }
    this.form.patchValue({ leadId: lead?.id ?? null, customerId: customer?.id ?? null, type, priority: lead?.priority ?? 'Medium' });
    this.setLink(customer ? 'customer' : 'lead');
    this.visible.set(true);
  }

  openEdit(f: FollowUp): void {
    this.setup('edit', f);
    this.loadAgents();
    this.fixedLead.set({ id: f.leadId ?? -f.customerId, label: f.leadCode ? `${f.leadCode} · ${f.customerName}` : `Customer · ${f.customerName}` });
    this.link.set(f.linkedTo);
    this.form.patchValue({ leadId: f.leadId, customerId: f.customerId, title: f.title, priority: f.priority, assignedAgentId: f.assignedAgentId, type: f.followUpType, dueDate: toLocalInput(new Date(f.dueDate)), notes: f.notes ?? '' });
    this.rules({ dueDate: [Validators.required], title: [Validators.maxLength(120)] });
    this.visible.set(true);
  }

  setLink(l: FollowUpLink): void {
    this.link.set(l);
    this.form.controls.leadId.setValidators(l === 'lead' ? Validators.required : null);
    this.form.controls.customerId.setValidators(l === 'customer' ? Validators.required : null);
    this.rules({ dueDate: [Validators.required, AppValidators.future], title: [Validators.maxLength(120)] });
    this.form.controls.leadId.updateValueAndValidity();
    this.form.controls.customerId.updateValueAndValidity();
  }

  private loadAgents(): void {
    if (!this.auth.hasRole('Agent')) this.admin.lookups().subscribe(l => this.agents.set(l.agents));
  }

  openComplete(f: FollowUp): void {
    this.setup('complete', f);
    this.rules({ outcome: [Validators.required, Validators.minLength(3)], dueDate: [Validators.required, AppValidators.future] });
    this.visible.set(true);
  }

  openReschedule(f: FollowUp): void {
    this.setup('reschedule', f);
    this.rules({ dueDate: [Validators.required, AppValidators.future] });
    this.visible.set(true);
  }

  private setup(mode: Mode, f: FollowUp | null): void {
    this.mode.set(mode);
    this.current.set(f);
    this.fixedLead.set(null);
    this.error.set(null);
    this.busy.set(false);
    Object.values(this.form.controls).forEach(c => c.clearValidators());
    this.form.reset({ leadId: null, customerId: null, title: '', priority: f?.priority ?? 'Medium', assignedAgentId: null, type: f?.followUpType ?? 'Call', dueDate: toLocalInput(defaultFollowUpDate(24)), notes: '', outcome: '', newLeadStatus: null, scheduleNext: true, reason: '' });
  }

  private rules(map: Partial<Record<keyof typeof this.form.controls, ReturnType<typeof Validators.compose>[]>>): void {
    for (const [k, v] of Object.entries(map)) {
      const c = this.form.get(k)!;
      c.setValidators(v as never);
      c.updateValueAndValidity();
    }
  }

  quickSet(hours: number): void { this.form.controls.dueDate.setValue(toLocalInput(defaultFollowUpDate(hours))); }

  save(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const v = this.form.getRawValue();
    const f = this.current();
    const iso = v.dueDate ? new Date(v.dueDate).toISOString() : null;
    this.busy.set(true);
    this.error.set(null);
    const fixed = this.fixedLead();
    const body = {
      linkedTo: this.link(), leadId: this.link() === 'lead' ? (fixed && fixed.id > 0 ? fixed.id : v.leadId) : null,
      customerId: this.link() === 'customer' ? (fixed && fixed.id < 0 ? -fixed.id : v.customerId) : null,
      title: v.title ?? '', priority: v.priority, assignedAgentId: v.assignedAgentId, followUpType: v.type, dueDate: iso!, notes: v.notes
    };
    const req$ = this.mode() === 'create' ? this.api.create(body)
      : this.mode() === 'edit' ? this.api.update(f!.id, body)
      : this.mode() === 'complete'
        ? this.api.complete(f!.id, { outcome: v.outcome!, newLeadStatus: v.newLeadStatus, nextFollowUpDate: v.scheduleNext ? iso : null, nextFollowUpType: v.type })
        : this.api.reschedule(f!.id, iso!, v.reason);
    req$.subscribe({
      next: () => {
        this.busy.set(false);
        this.visible.set(false);
        this.notify.success(this.mode() === 'complete' ? 'Follow-up completed' : this.mode() === 'reschedule' ? 'Follow-up rescheduled' : this.mode() === 'edit' ? 'Follow-up updated' : 'Follow-up scheduled');
        this.saved.emit();
      },
      error: e => { this.busy.set(false); applyServerErrors(this.form, fieldErrors(e)); this.error.set(problemMessage(e) ?? 'Could not save.'); }
    });
  }
}
