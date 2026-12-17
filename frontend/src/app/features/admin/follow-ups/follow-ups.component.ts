import { ChangeDetectionStrategy, Component, ViewChild, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { IconComponent } from '../../../shared/components/icon.component';
import { AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, PagerComponent, StatusBadgeComponent } from '../../../shared/components/ui.components';
import { FollowUpDialogComponent } from '../shared/follow-up-dialog.component';
import { FollowUpApi, LeadApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { ConfirmService, NotifyService, SeoService } from '../../../core/services/ui.services';
import { FollowUp, FollowUpSummary, FollowUpType, LeadItem, LeadPriority } from '../../../core/models/models';
import { mailLink, telLink, timeAgo, whatsappLink } from '../../../core/utils/format';
import { problemMessage } from '../../../core/utils/errors';
import { OPTS, loadOnChange } from '../shared/admin-helpers';

type Bucket = 'today' | 'overdue' | 'upcoming' | 'completed';

@Component({
  selector: 'app-follow-ups',
  imports: [RouterLink, DatePipe, IconComponent, AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent,
    PageHeaderComponent, PagerComponent, StatusBadgeComponent, FollowUpDialogComponent],
  templateUrl: './follow-ups.component.html',
  styleUrl: './follow-ups.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class FollowUpsComponent {
  private readonly api = inject(FollowUpApi);
  private readonly leads = inject(LeadApi);
  private readonly notify = inject(NotifyService);
  private readonly confirm = inject(ConfirmService);
  readonly auth = inject(AuthService);
  @ViewChild(FollowUpDialogComponent) dialog!: FollowUpDialogComponent;

  readonly bucket = signal<Bucket>((inject(ActivatedRoute).snapshot.queryParamMap.get('bucket') as Bucket) ?? 'today');
  readonly type = signal<FollowUpType | null>(null);
  readonly priority = signal<LeadPriority | null>(null);
  readonly q = signal('');
  readonly page = signal(1);
  readonly summaryState = loadOnChange(signal(0), () => this.api.summary());
  readonly summary = computed(() => this.summaryState().data);
  readonly noNextState = loadOnChange(signal(0), () => this.api.withoutNextAction());
  readonly noNext = computed(() => this.noNextState().data ?? []);
  readonly listState = loadOnChange(computed(() => ({ bucket: this.bucket(), type: this.type(), priority: this.priority(), q: this.q(), page: this.page(), pageSize: 20 })), p => this.api.list(p));
  readonly state = computed(() => {
    const s = this.listState();
    return { status: s.status, items: s.data?.items ?? [], totalPages: s.data?.totalPages ?? 1, total: s.data?.totalCount ?? 0 };
  });
  readonly typeOpts = [{ id: null, name: 'All actions' }, ...OPTS.followUpType];
  readonly priorityOpts = [{ id: null, name: 'Any priority' }, ...OPTS.priority];
  readonly hasFilters = computed(() => !!(this.type() || this.priority() || this.q()));
  clearFilters(input: HTMLInputElement): void { input.value = ''; this.type.set(null); this.priority.set(null); this.q.set(''); this.page.set(1); }
  readonly tabs: { id: Bucket; label: string; key: keyof FollowUpSummary }[] = [
    { id: 'today', label: "Today's", key: 'today' }, { id: 'overdue', label: 'Overdue', key: 'overdue' },
    { id: 'upcoming', label: 'Upcoming', key: 'upcoming' }, { id: 'completed', label: 'Completed (7 days)', key: 'completedThisWeek' },
  ];

  constructor() { inject(SeoService).set({ title: 'Follow-ups', noIndex: true }); }

  set<T>(s: { set(v: T): void }, v: T): void { s.set(v); this.page.set(1); }
  private timer?: ReturnType<typeof setTimeout>;
  onSearch(v: string): void { clearTimeout(this.timer); this.timer = setTimeout(() => this.set(this.q, v), 350); }
  goPage(p: number): void { this.page.set(p); }
  sel(e: Event): string | null { return (e.target as HTMLSelectElement).value || null; }

  /** Contact actions open the channel and log it on the lead timeline. */
  contact(f: FollowUp, channel: 'Call' | 'WhatsApp' | 'Email'): void {
    if (f.leadId !== null) this.leads.addNote(f.leadId, `${channel} started from follow-ups by ${this.auth.user()?.fullName}`, channel).subscribe({ error: () => undefined });
  }

  meeting(f: FollowUp): void {
    if (f.leadId !== null) this.dialog.openCreate({ id: f.leadId, leadCode: f.leadCode, customerName: f.customerName, priority: f.priority }, 'Meeting');
    else this.dialog.openCreate(undefined, 'Meeting', { id: f.customerId, fullName: f.customerName });
  }
  /** Due earlier today but not yet done — shown as overdue in the Today tab too. */
  late(f: FollowUp): boolean { return f.status === 'Pending' && f.isOverdue; }

  async cancel(f: FollowUp): Promise<void> {
    if (!(await this.confirm.confirm({ title: 'Cancel follow-up?', message: `Cancel this ${f.followUpType.toLowerCase()} with ${f.customerName}?`, confirmText: 'Cancel follow-up', cancelText: 'Keep', danger: true }))) return;
    this.api.cancel(f.id).subscribe({ next: () => this.notify.success('Follow-up cancelled'), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }

  icon(t: FollowUpType): string { return ({ Call: 'phone', WhatsApp: 'whatsapp', Email: 'mail', Meeting: 'users' } as const)[t]; }
  tel(f: FollowUp): string { return telLink(f.customerPhone); }
  wa(f: FollowUp): string { return whatsappLink(f.customerPhone, `Hi ${f.customerName}, this is ${this.auth.user()?.fullName ?? ''} from PropertyPro${f.propertyTitle ? ' regarding ' + f.propertyTitle : ''}.`); }
  mail(f: FollowUp): string { return mailLink(f.customerEmail, f.propertyTitle ? `About ${f.propertyTitle}` : 'Your property requirement'); }
  ago(d: string): string { return timeAgo(d); }
}
