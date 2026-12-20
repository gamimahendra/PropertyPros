import { ChangeDetectionStrategy, Component, ViewChild, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, of } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import {
  AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, SortHeaderComponent, StatusBadgeComponent, TableFooterComponent
} from '../../../shared/components/ui.components';
import { LeadFormDialogComponent } from '../shared/lead-form-dialog.component';
import { LeadActionDialogComponent } from '../shared/lead-action-dialog.component';
import { VisitFormDialogComponent } from '../shared/visit-form-dialog.component';
import { FollowUpDialogComponent } from '../shared/follow-up-dialog.component';
import { AdminApi, LeadApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { ConfirmService, NotifyService, SeoService } from '../../../core/services/ui.services';
import { LeadItem, LeadPriority, LeadSource, LeadStatus } from '../../../core/models/models';
import { LEAD_PIPELINE, LEAD_STATUS_LABELS, PRIORITY_LABELS, formatPrice, telLink, timeAgo, whatsappLink } from '../../../core/utils/format';
import { endOfDayIso, toIso } from '../../../core/utils/format';
import { problemMessage } from '../../../core/utils/errors';
import { OPTS, loadOnChange } from '../shared/admin-helpers';

@Component({
  selector: 'app-lead-list',
  imports: [RouterLink, DatePipe, IconComponent, AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent,
    SortHeaderComponent, StatusBadgeComponent, TableFooterComponent, LeadFormDialogComponent, LeadActionDialogComponent, VisitFormDialogComponent, FollowUpDialogComponent],
  templateUrl: './lead-list.component.html',
  styleUrl: './lead-list.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class LeadListComponent {
  private readonly api = inject(LeadApi);
  private readonly admin = inject(AdminApi);
  private readonly notify = inject(NotifyService);
  private readonly confirm = inject(ConfirmService);
  private readonly router = inject(Router);
  readonly auth = inject(AuthService);
  @ViewChild(LeadFormDialogComponent) leadDialog!: LeadFormDialogComponent;
  @ViewChild(LeadActionDialogComponent) actionDialog!: LeadActionDialogComponent;
  @ViewChild(VisitFormDialogComponent) visitDialog!: VisitFormDialogComponent;
  @ViewChild(FollowUpDialogComponent) followDialog!: FollowUpDialogComponent;

  private readonly qp = inject(ActivatedRoute).snapshot.queryParamMap;
  readonly opts = OPTS;
  readonly stages = LEAD_PIPELINE;
  readonly stageLabels = LEAD_STATUS_LABELS;
  readonly openStages = LEAD_PIPELINE.filter(s => s !== 'Converted' && s !== 'Lost');
  readonly view = signal<'table' | 'board'>(this.qp.get('view') === 'board' ? 'board' : 'table');
  readonly q = signal(this.qp.get('q') ?? '');
  readonly status = signal<LeadStatus | null>((this.qp.get('status') as LeadStatus) ?? null);
  readonly source = signal<LeadSource | null>(null);
  readonly priority = signal<LeadPriority | null>(null);
  readonly agentId = signal<number | null>(null);
  readonly from = signal('');
  readonly to = signal('');
  readonly dueOnly = signal(false);
  readonly sort = signal('-createdDate');
  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly menuFor = signal<number | null>(null);
  readonly dragId = signal<number | null>(null);
  readonly overStage = signal<LeadStatus | null>(null);

  readonly agents = toSignal(this.admin.lookups().pipe(catchError(() => of(null))), { initialValue: null });
  readonly pipeline = loadOnChange(signal(0), () => this.api.pipeline());
  readonly total = computed(() => (this.pipeline().data ?? []).reduce((s, p) => s + p.count, 0));

  private readonly filters = computed(() => ({
    q: this.q(), source: this.source(), priority: this.priority(), agentId: this.agentId(), dueOnly: this.dueOnly(),
    from: this.from() ? toIso(this.from()) : null, to: this.to() ? endOfDayIso(this.to()) : null
  }));
  readonly tableState = loadOnChange(computed(() => ({ ...this.filters(), status: this.status(), sort: this.sort(), page: this.page(), pageSize: this.pageSize(), v: this.view() })),
    p => (p.v === 'table' ? this.api.list(p) : of(null)));
  readonly boardState = loadOnChange(computed(() => ({ ...this.filters(), v: this.view() })), p => (p.v === 'board' ? this.api.board(p) : of(null)));
  readonly result = computed(() => this.tableState().data);
  readonly board = computed(() => {
    const map: Partial<Record<LeadStatus, LeadItem[]>> = {};
    for (const l of this.boardState().data ?? []) (map[l.status] ??= []).push(l);
    return map;
  });
  readonly hasFilters = computed(() => !!(this.q() || this.source() || this.priority() || this.agentId() || this.from() || this.to() || this.dueOnly()));

  constructor() { inject(SeoService).set({ title: 'Leads', noIndex: true }); }

  stageCount(s: LeadStatus): number { return this.pipeline().data?.find(p => p.status === s)?.count ?? 0; }
  set<T>(sig: { set(v: T): void }, v: T): void { sig.set(v); this.page.set(1); }
  sel(e: Event): string | null { return (e.target as HTMLSelectElement).value || null; }
  private timer?: ReturnType<typeof setTimeout>;
  onSearch(v: string): void { clearTimeout(this.timer); this.timer = setTimeout(() => this.set(this.q, v), 250); }
  clear(): void { this.q.set(''); this.source.set(null); this.priority.set(null); this.agentId.set(null); this.from.set(''); this.to.set(''); this.dueOnly.set(false); this.page.set(1); }
  setView(v: 'table' | 'board'): void { this.view.set(v); this.router.navigate([], { queryParams: { view: v === 'board' ? 'board' : null }, queryParamsHandling: 'merge', replaceUrl: true }); }

  budget(l: LeadItem): string {
    if (!l.budgetMin && !l.budgetMax) return '—';
    if (l.budgetMin && l.budgetMax) return `${formatPrice(l.budgetMin, { short: true })} – ${formatPrice(l.budgetMax, { short: true })}`;
    return formatPrice((l.budgetMax ?? l.budgetMin)!, { short: true });
  }
  isOverdue(d: string): boolean { return new Date(d).getTime() < Date.now(); }
  ago(d: string): string { return timeAgo(d); }
  tel(l: LeadItem): string { return telLink(l.customerPhone); }
  wa(l: LeadItem): string { return whatsappLink(l.customerPhone, `Hi ${l.customerName}, this is ${this.auth.user()?.fullName ?? ''} from PropertyPro regarding your property enquiry.`); }
  isOpen(l: LeadItem): boolean { return l.status !== 'Converted' && l.status !== 'Lost'; }

  // ── Row actions ──
  move(l: LeadItem, s: LeadStatus): void {
    this.menuFor.set(null);
    if (s === l.status) return;
    if (!this.isOpen(l)) { this.notify.warning('This lead is closed. Edit it to reopen.'); return; }
    if (s === 'Converted') { this.actionDialog.open('convert', l); return; }
    if (s === 'Lost') { this.actionDialog.open('lost', l); return; }
    this.api.setStatus(l.id, s).subscribe({ next: () => this.notify.success(`${l.customerName} → ${LEAD_STATUS_LABELS[s]}`), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }
  setPriority(l: LeadItem, p: LeadPriority): void {
    this.menuFor.set(null);
    if (p === l.priority) return;
    this.api.setPriority(l.id, p).subscribe({ next: () => this.notify.success(`${l.customerName}: priority ${PRIORITY_LABELS[p]}`), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }
  assign(l: LeadItem, agentId: string | null): void {
    this.menuFor.set(null);
    const id = agentId ? Number(agentId) : null;
    if (id === l.assignedAgentId) return;
    this.api.assign(l.id, id).subscribe({ next: () => this.notify.success(id ? `${l.leadCode} assigned` : `${l.leadCode} unassigned`), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }
  async remove(l: LeadItem): Promise<void> {
    this.menuFor.set(null);
    if (!(await this.confirm.confirm({ title: 'Delete lead?', message: `${l.leadCode} (${l.customerName}) will be removed. Its pending follow-ups and scheduled visits are cancelled; the customer record is kept.`, confirmText: 'Delete', danger: true }))) return;
    this.api.delete(l.id).subscribe({ next: () => this.notify.success('Lead deleted'), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }
  open(l: LeadItem): void { this.router.navigate(['/admin/leads', l.id]); }

  // ── Kanban drag & drop (native HTML5 DnD) ──
  onDragStart(e: DragEvent, l: LeadItem): void {
    this.dragId.set(l.id);
    e.dataTransfer?.setData('text/plain', String(l.id));
    if (e.dataTransfer) e.dataTransfer.effectAllowed = 'move';
  }
  onDragOver(e: DragEvent, s: LeadStatus): void { e.preventDefault(); this.overStage.set(s); }
  onDrop(e: DragEvent, s: LeadStatus): void {
    e.preventDefault();
    this.overStage.set(null);
    const id = this.dragId() ?? Number(e.dataTransfer?.getData('text/plain'));
    this.dragId.set(null);
    const lead = (this.boardState().data ?? []).find(l => l.id === id);
    if (lead) this.move(lead, s);
  }
}
