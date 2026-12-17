import { ChangeDetectionStrategy, Component, ViewChild, computed, inject, signal } from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, of } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, StatusBadgeComponent } from '../../../shared/components/ui.components';
import { VisitFormDialogComponent } from '../shared/visit-form-dialog.component';
import { VisitActionDialogComponent } from '../shared/visit-action-dialog.component';
import { AdminApi, SiteVisitApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { ConfirmService, NotifyService, SeoService } from '../../../core/services/ui.services';
import { SiteVisit, SiteVisitStatus } from '../../../core/models/models';
import { telLink, whatsappLink } from '../../../core/utils/format';
import { problemMessage } from '../../../core/utils/errors';
import { OPTS, loadOnChange } from '../shared/admin-helpers';

type Bucket = 'upcoming' | 'today' | 'past' | 'all' | 'range';
const DAY = 86_400_000;
const startOfDay = (d: Date) => new Date(d.getFullYear(), d.getMonth(), d.getDate());
const dayKey = (d: Date) => `${d.getFullYear()}-${d.getMonth()}-${d.getDate()}`;

@Component({
  selector: 'app-site-visits',
  imports: [RouterLink, DatePipe, NgTemplateOutlet, IconComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, StatusBadgeComponent,
    VisitFormDialogComponent, VisitActionDialogComponent],
  templateUrl: './site-visits.component.html',
  styleUrl: './site-visits.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SiteVisitsComponent {
  private readonly api = inject(SiteVisitApi);
  private readonly admin = inject(AdminApi);
  private readonly notify = inject(NotifyService);
  private readonly confirm = inject(ConfirmService);
  readonly auth = inject(AuthService);
  @ViewChild(VisitFormDialogComponent) dialog!: VisitFormDialogComponent;
  @ViewChild(VisitActionDialogComponent) action!: VisitActionDialogComponent;

  readonly opts = OPTS;
  readonly view = signal<'list' | 'calendar'>(inject(ActivatedRoute).snapshot.queryParamMap.get('view') === 'calendar' ? 'calendar' : 'list');
  readonly bucket = signal<Bucket>('upcoming');
  readonly status = signal<SiteVisitStatus | null>(null);
  readonly agentId = signal<number | null>(null);
  readonly q = signal('');
  readonly dateFrom = signal('');
  readonly dateTo = signal('');
  readonly rangeError = computed(() => (this.dateFrom() && this.dateTo() && this.dateFrom() > this.dateTo() ? 'The start date is after the end date.' : null));
  readonly month = signal(startOfDay(new Date(new Date().getFullYear(), new Date().getMonth(), 1)));
  readonly selectedDay = signal<Date>(startOfDay(new Date()));
  readonly agents = toSignal(this.admin.lookups().pipe(catchError(() => of(null))), { initialValue: null });
  readonly buckets: { id: Bucket; label: string }[] = [{ id: 'upcoming', label: 'Upcoming' }, { id: 'today', label: 'Today' }, { id: 'past', label: 'Past' }, { id: 'all', label: 'All' }, { id: 'range', label: 'Date range' }];
  readonly weekdays = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];

  // ── List view ──
  private readonly listParams = computed(() => {
    const today = startOfDay(new Date()).getTime();
    const b = this.bucket();
    const range = b === 'today' ? { from: new Date(today).toISOString(), to: new Date(today + DAY - 1).toISOString() }
      : b === 'upcoming' ? { from: new Date().toISOString(), to: null } : b === 'past' ? { from: null, to: new Date().toISOString() }
      : b === 'range' ? { from: this.dateFrom() ? new Date(this.dateFrom() + 'T00:00:00').toISOString() : null, to: this.dateTo() ? new Date(this.dateTo() + 'T23:59:59').toISOString() : null }
      : { from: null, to: null };
    return { q: this.q(), status: this.status(), agentId: this.agentId(), ...range, pageSize: 100, sort: b === 'past' || b === 'all' ? '-visitDate' : 'visitDate', v: this.view() };
  });
  readonly listState = loadOnChange(this.listParams, p => (p.v === 'list' ? this.api.list(p) : of(null)));
  readonly grouped = computed(() => {
    const groups = new Map<string, { date: Date; items: SiteVisit[] }>();
    for (const v of this.listState().data?.items ?? []) {
      const d = startOfDay(new Date(v.visitDate));
      const g = groups.get(dayKey(d)) ?? { date: d, items: [] };
      g.items.push(v);
      groups.set(dayKey(d), g);
    }
    return [...groups.values()];
  });

  // ── Calendar view (month grid, Monday first) ──
  readonly gridDays = computed(() => {
    const first = this.month();
    const offset = (first.getDay() + 6) % 7;
    const start = new Date(first.getFullYear(), first.getMonth(), 1 - offset);
    return Array.from({ length: 42 }, (_, i) => new Date(start.getFullYear(), start.getMonth(), start.getDate() + i));
  });
  private readonly calParams = computed(() => {
    const days = this.gridDays();
    return { from: days[0]!.toISOString(), to: new Date(days[41]!.getTime() + DAY - 1).toISOString(), agentId: this.agentId(), v: this.view(), status: this.status() };
  });
  readonly calState = loadOnChange(this.calParams, p => (p.v === 'calendar' ? this.api.range(p.from, p.to, p.agentId) : of(null)));
  readonly byDay = computed(() => {
    const map = new Map<string, SiteVisit[]>();
    for (const v of this.calState().data ?? []) {
      if (this.status() && v.status !== this.status()) continue;
      const k = dayKey(new Date(v.visitDate));
      map.set(k, [...(map.get(k) ?? []), v]);
    }
    return map;
  });
  readonly selectedVisits = computed(() => this.byDay().get(dayKey(this.selectedDay())) ?? []);

  constructor() { inject(SeoService).set({ title: 'Site Visits', noIndex: true }); }

  sel(e: Event): string | null { return (e.target as HTMLSelectElement).value || null; }
  private timer?: ReturnType<typeof setTimeout>;
  onSearch(v: string): void { clearTimeout(this.timer); this.timer = setTimeout(() => this.q.set(v), 250); }

  visitsOn(d: Date): SiteVisit[] { return this.byDay().get(dayKey(d)) ?? []; }
  isToday(d: Date): boolean { return dayKey(d) === dayKey(new Date()); }
  inMonth(d: Date): boolean { return d.getMonth() === this.month().getMonth(); }
  isSelected(d: Date): boolean { return dayKey(d) === dayKey(this.selectedDay()); }
  shiftMonth(delta: number): void { const m = this.month(); this.month.set(new Date(m.getFullYear(), m.getMonth() + delta, 1)); }
  goToday(): void { const t = new Date(); this.month.set(new Date(t.getFullYear(), t.getMonth(), 1)); this.selectedDay.set(startOfDay(t)); }
  pickDay(d: Date): void { this.selectedDay.set(d); if (!this.inMonth(d)) this.month.set(new Date(d.getFullYear(), d.getMonth(), 1)); }
  scheduleOn(d: Date): void {
    const slot = new Date(d);
    slot.setHours(11, 0, 0, 0);
    if (slot.getTime() < Date.now()) { const t = new Date(Date.now() + 3_600_000); t.setMinutes(0, 0, 0); this.dialog.open(undefined, { date: t }); return; }
    this.dialog.open(undefined, { date: slot });
  }
  dayLabel(d: Date): string { return d.toLocaleDateString('en-IN', { weekday: 'long', day: 'numeric', month: 'long' }); }

  confirmVisit(v: SiteVisit): void {
    this.api.setStatus(v.id, 'Confirmed').subscribe({ next: () => this.notify.success('Visit confirmed'), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }
  noShow(v: SiteVisit): void {
    this.api.setStatus(v.id, 'NoShow').subscribe({ next: () => this.notify.info('Marked as no-show'), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }
  async cancelVisit(v: SiteVisit): Promise<void> {
    if (!(await this.confirm.confirm({ title: 'Cancel visit?', message: `Cancel the visit with ${v.customerName} on ${new Date(v.visitDate).toLocaleString('en-IN', { dateStyle: 'medium', timeStyle: 'short' })}?`, confirmText: 'Cancel visit', cancelText: 'Keep', danger: true }))) return;
    this.api.setStatus(v.id, 'Cancelled').subscribe({ next: () => this.notify.success('Visit cancelled'), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }

  isPast(v: SiteVisit): boolean { return new Date(v.visitDate).getTime() < Date.now(); }
  isOpen(v: SiteVisit): boolean { return v.status === 'Scheduled' || v.status === 'Confirmed'; }
  tel(v: SiteVisit): string { return telLink(v.customerPhone); }
  wa(v: SiteVisit): string {
    return whatsappLink(v.customerPhone, `Hi ${v.customerName}, reminder of your site visit to ${v.propertyTitle} on ${new Date(v.visitDate).toLocaleString('en-IN', { dateStyle: 'medium', timeStyle: 'short' })}. — PropertyPro`);
  }
}
