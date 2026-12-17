import { ModalComponent } from '../../../shared/components/overlays.component';
import { newSubmissionId } from '../../../core/utils/submission-id';
import { AfterViewInit, ChangeDetectionStrategy, Component, ViewChild, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, map, of } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, StatusBadgeComponent } from '../../../shared/components/ui.components';
import { LeadFormDialogComponent } from '../shared/lead-form-dialog.component';
import { LeadActionDialogComponent } from '../shared/lead-action-dialog.component';
import { VisitFormDialogComponent } from '../shared/visit-form-dialog.component';
import { FollowUpDialogComponent } from '../shared/follow-up-dialog.component';
import { AdminApi, LeadApi, LeadMailStatus } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { ConfirmService, NotifyService, SeoService } from '../../../core/services/ui.services';
import { OPTS } from '../shared/admin-helpers';
import { FollowUp, LeadDetail, LeadPriority, LeadStatus } from '../../../core/models/models';
import {
  PRIORITY_LABELS,
  FURNISHING_LABELS, LEAD_PIPELINE, LEAD_STATUS_LABELS, PROPERTY_TYPE_LABELS, formatPrice, telLink, timeAgo, whatsappLink
} from '../../../core/utils/format';
import { problemMessage } from '../../../core/utils/errors';
import { DataChanges } from '../../../core/services/api.service';

const ACTIVITY_ICON: Record<string, string> = {
  Created: 'plus', Note: 'message', StatusChanged: 'refresh', Assigned: 'user-check', Call: 'phone', WhatsApp: 'whatsapp', Email: 'mail',
  Meeting: 'users', SiteVisit: 'calendar', FollowUp: 'clock', Converted: 'award', Lost: 'x-circle', PriorityChanged: 'flame'
};

@Component({
  selector: 'app-lead-detail',
  imports: [ModalComponent, RouterLink, DatePipe, IconComponent, AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent,
    StatusBadgeComponent, LeadFormDialogComponent, LeadActionDialogComponent, VisitFormDialogComponent, FollowUpDialogComponent],
  templateUrl: './lead-detail.component.html',
  styleUrl: './lead-detail.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class LeadDetailComponent implements AfterViewInit {
  private readonly api = inject(LeadApi);
  private readonly admin = inject(AdminApi);
  private readonly notify = inject(NotifyService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  readonly priorities = OPTS.priority;
  readonly auth = inject(AuthService);
  @ViewChild(LeadFormDialogComponent) leadDialog!: LeadFormDialogComponent;
  @ViewChild(LeadActionDialogComponent) actionDialog!: LeadActionDialogComponent;
  @ViewChild(VisitFormDialogComponent) visitDialog!: VisitFormDialogComponent;
  @ViewChild(FollowUpDialogComponent) followDialog!: FollowUpDialogComponent;

  readonly id = input.required<string>();
  readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  readonly d = signal<LeadDetail | null>(null);
  readonly note = signal('');
  readonly noteType = signal('Note');
  readonly busy = signal(false);
  readonly stages: LeadStatus[] = LEAD_PIPELINE.filter(s => s !== 'Lost');
  readonly labels = LEAD_STATUS_LABELS;
  readonly noteTypes = [{ id: 'Note', name: 'Note' }, { id: 'Call', name: 'Call log' }, { id: 'WhatsApp', name: 'WhatsApp' }, { id: 'Email', name: 'Email' }, { id: 'Meeting', name: 'Meeting' }];
  readonly agents = toSignal(this.admin.lookups().pipe(map(l => [{ id: null as number | null, name: 'Unassigned' }, ...l.agents.map(a => ({ id: a.id as number | null, name: a.name }))]), catchError(() => of([]))), { initialValue: [] });

  readonly lead = computed(() => this.d()?.lead ?? null);
  readonly isOpen = computed(() => { const l = this.lead(); return !!l && l.status !== 'Converted' && l.status !== 'Lost'; });
  readonly stageIndex = computed(() => this.stages.indexOf(this.lead()?.status as LeadStatus));
  readonly pendingFollowUps = computed(() => (this.d()?.followUps ?? []).filter(f => f.status === 'Pending').sort((a, b) => a.dueDate.localeCompare(b.dueDate)));
  readonly pastFollowUps = computed(() => (this.d()?.followUps ?? []).filter(f => f.status !== 'Pending'));
  readonly reqRows = computed(() => {
    const l = this.lead();
    if (!l) return [];
    return [
      ['Requirement', l.requirement], ['Purpose', l.purpose === 'Rent' ? 'Rent' : l.purpose === 'Sale' ? 'Buy' : null],
      ['Property type', l.propertyType ? PROPERTY_TYPE_LABELS[l.propertyType] : null], ['BHK', l.bhk ? `${l.bhk} BHK` : null],
      ['Budget', this.budget()], ['Preferred location', l.preferredLocation], ['Source', l.source], ['Created', new Date(l.createdDate).toLocaleString('en-IN', { dateStyle: 'medium', timeStyle: 'short' })],
    ].filter(r => r[1]).map(r => ({ k: r[0]!, v: r[1]! }));
  });
  readonly furnishing = FURNISHING_LABELS;

  constructor() {
    inject(SeoService).set({ title: 'Lead', noIndex: true });
    const store = inject(DataChanges);
    // Reload when the route id changes or any data is saved (dialogs, status changes…).
    effect(() => { const id = Number(this.id()); store.changes(); untracked(() => this.load(id)); });
  }

  ngAfterViewInit(): void {
    const frag = this.route.snapshot.fragment;
    if (frag) setTimeout(() => document.getElementById('ld-' + frag)?.scrollIntoView({ behavior: 'smooth', block: 'center' }), 600);
  }

  load(id = Number(this.id())): void {
    if (!this.d()) this.status.set('loading');
    this.api.get(id).subscribe({ next: d => { this.d.set(d); this.status.set('ready'); }, error: () => this.status.set('error') });
  }

  moveTo(s: LeadStatus): void {
    const l = this.lead()!;
    if (s === l.status || !this.isOpen()) return;
    if (s === 'Converted') { this.actionDialog.open('convert', l); return; }
    if (s === 'Lost') { this.actionDialog.open('lost', l); return; }
    this.api.setStatus(l.id, s).subscribe({ next: () => { this.notify.success(`Moved to ${LEAD_STATUS_LABELS[s]}`); }, error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }

  assign(agentId: number | null): void {
    const l = this.lead()!;
    if (agentId === l.assignedAgentId) return;
    this.api.assign(l.id, agentId).subscribe({ next: () => this.notify.success('Lead assigned'), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }

  setPriority(p: string): void {
    const l = this.lead()!;
    if (p === l.priority) return;
    this.api.setPriority(l.id, p as LeadPriority).subscribe({ next: () => this.notify.success(`Priority set to ${PRIORITY_LABELS[p as LeadPriority]}`), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }

  async remove(): Promise<void> {
    const l = this.lead()!;
    if (!(await this.confirm.confirm({ title: 'Delete lead?', message: `${l.leadCode} (${l.customerName}) will be removed. Its pending follow-ups and scheduled visits are cancelled; the customer record is kept.`, confirmText: 'Delete lead', danger: true }))) return;
    this.api.delete(l.id).subscribe({ next: () => { this.notify.success('Lead deleted'); this.router.navigate(['/admin/leads']); }, error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }

  addNote(): void {
    const text = this.note().trim();
    if (text.length < 2) { this.notify.warning('Write a note first'); return; }
    this.busy.set(true);
    this.api.addNote(this.lead()!.id, text, this.noteType()).subscribe({
      next: () => { this.busy.set(false); this.note.set(''); this.notify.success('Activity added'); },
      error: e => { this.busy.set(false); this.notify.error(problemMessage(e) ?? 'Failed'); }
    });
  }

  /** Quick contact actions also log an activity so the timeline stays complete. */
  logContact(kind: 'Call' | 'WhatsApp'): void {
    const l = this.lead()!;
    this.api.addNote(l.id, `${kind} initiated from CRM by ${this.auth.user()?.fullName}`, kind).subscribe({ error: () => undefined });
  }

  budget(): string {
    const l = this.lead();
    if (!l || (!l.budgetMin && !l.budgetMax)) return '';
    if (l.budgetMin && l.budgetMax) return `${formatPrice(l.budgetMin)} – ${formatPrice(l.budgetMax)}`;
    return formatPrice((l.budgetMax ?? l.budgetMin)!);
  }
  icon(t: string): string { return ACTIVITY_ICON[t] ?? 'info'; }
  ago(d: string): string { return timeAgo(d); }
  tel(): string { return telLink(this.lead()?.customerPhone); }
  wa(): string { const l = this.lead()!; return whatsappLink(l.customerPhone, `Hi ${l.customerName}, this is ${this.auth.user()?.fullName ?? ''} from PropertyPro.`); }
  readonly emailOpen = signal(false);
  readonly sendingEmail = signal(false);
  readonly emailBody = signal('');
  readonly deliveries = signal<LeadMailStatus[]>([]);
  readonly emailError = signal('');
  readonly queued = signal(false);
  private emailKey = '';
  private emailLeadId = 0;

  openEmail(): void {
    const lead = this.lead();
    if (!lead) return;
    this.emailLeadId = lead.id;
    this.emailKey = newSubmissionId();
    this.emailBody.set(`Hello ${lead.customerName},\n\nI’m following up on your property requirement. Please reply with a convenient time to discuss it.\n\nRegards,\nPropertyPro Team`);
    this.emailError.set('');
    this.deliveries.set([]);
    this.queued.set(false);
    this.emailOpen.set(true);
    this.refreshEmails();
  }

  refreshEmails(): void {
    const id = this.emailLeadId;
    this.api.emailHistory(id).subscribe({
      next: rows => { if (id === this.emailLeadId) this.deliveries.set(rows); },
      error: () => this.notify.error('Could not load delivery history. Check the API and lead email schema.')
    });
  }

  sendEmail(): void {
    if (this.sendingEmail() || this.queued() || !this.emailBody().trim()) return;
    this.sendingEmail.set(true);
    this.emailError.set('');
    this.api.queueEmail(this.emailLeadId, this.emailKey, this.emailBody().trim()).subscribe({
      next: () => {
        this.sendingEmail.set(false);
        this.queued.set(true);
        this.notify.success('Email queued for customer and admin');
        this.refreshEmails();
      },
      error: e => {
        this.sendingEmail.set(false);
        this.emailError.set(e.error?.detail || problemMessage(e) || 'Could not queue the email.');
      }
    });
  }
  overdue(f: FollowUp): boolean { return new Date(f.dueDate).getTime() < Date.now(); }
  price(v: number): string { return formatPrice(v); }
}
