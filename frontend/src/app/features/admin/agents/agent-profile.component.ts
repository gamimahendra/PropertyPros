import { ChangeDetectionStrategy, Component, ViewChild, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { ColumnChartComponent } from '../../../shared/components/charts.component';
import { DataChanges } from '../../../core/services/api.service';
import { IconComponent } from '../../../shared/components/icon.component';
import { AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, StatusBadgeComponent } from '../../../shared/components/ui.components';
import { PropertyCardComponent } from '../../../shared/components/property-card.component';
import { AgentFormDialogComponent } from '../shared/agent-form-dialog.component';
import { AgentHandoverDialogComponent } from '../shared/agent-handover-dialog.component';
import { NotifyService } from '../../../core/services/ui.services';
import { problemMessage } from '../../../core/utils/errors';
import { AgentApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { SeoService } from '../../../core/services/ui.services';
import { AgentProfile } from '../../../core/models/models';
import { LEAD_STATUS_LABELS, formatPrice, mailLink, telLink, whatsappLink } from '../../../core/utils/format';

@Component({
  selector: 'app-agent-profile',
  imports: [RouterLink, DatePipe, ColumnChartComponent, IconComponent, AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, StatusBadgeComponent, PropertyCardComponent, AgentFormDialogComponent, AgentHandoverDialogComponent],
  templateUrl: './agent-profile.component.html',
  styles: [`
    .back{display:inline-flex;gap:6px;align-items:center;font-size:var(--pp-text-sm);font-weight:600;color:var(--pp-ink-500);margin-bottom:12px}
    .ap-head{display:flex;gap:20px;align-items:center;flex-wrap:wrap;padding:22px}.ap-head h1{font-size:1.5rem}.ap-head .grow{flex:1;min-width:240px}
    .kpis{display:grid;grid-template-columns:repeat(6,1fr);gap:12px;margin:16px 0 20px}.kpis .panel{padding:14px 16px}
    .props{display:grid;grid-template-columns:repeat(auto-fill,minmax(230px,1fr));gap:14px}
    .pipe{display:flex;flex-direction:column;gap:10px}.pipe__row{display:grid;grid-template-columns:100px 1fr 30px;gap:10px;align-items:center;font-size:var(--pp-text-sm)}
    .bar{height:8px;background:var(--pp-ink-100);border-radius:999px;overflow:hidden}.bar span{display:block;height:100%;background:var(--pp-blue-600);border-radius:999px}
    .target{margin-top:12px;font-size:var(--pp-text-sm)}
    @media (max-width:1100px){.kpis{grid-template-columns:repeat(3,1fr)}}@media (max-width:560px){.kpis{grid-template-columns:repeat(2,1fr)}}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AgentProfileComponent {
  private readonly api = inject(AgentApi);
  readonly auth = inject(AuthService);
  @ViewChild(AgentFormDialogComponent) dialog!: AgentFormDialogComponent;
  @ViewChild(AgentHandoverDialogComponent) handover!: AgentHandoverDialogComponent;
  private readonly router = inject(Router);
  private readonly notify = inject(NotifyService);
  onHandover(mode: 'deactivate' | 'delete'): void { if (mode === 'delete') this.router.navigate(['/admin/agents']); }
  activate(): void {
    const a = this.p()!.agent;
    this.api.activate(a.id).subscribe({ next: () => this.notify.success(`${a.fullName} reactivated`), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }
  readonly id = input.required<string>();
  readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  readonly p = signal<AgentProfile | null>(null);
  readonly labels = LEAD_STATUS_LABELS;
  readonly pipeMax = computed(() => Math.max(1, ...(this.p()?.pipeline ?? []).map(s => s.count)));
  readonly thisMonth = computed(() => this.p()?.monthlySales.at(-1)?.value ?? 0);
  readonly targetPct = computed(() => { const t = this.p()?.monthlyTarget; return t ? Math.min(100, Math.round((this.thisMonth() / t) * 100)) : null; });

  constructor() {
    inject(SeoService).set({ title: 'Agent', noIndex: true });
    const store = inject(DataChanges);
    effect(() => { const id = Number(this.id()); store.changes(); untracked(() => this.load(id)); });
  }

  load(id = Number(this.id())): void {
    if (!this.p()) this.status.set('loading');
    this.api.profile(id).subscribe({ next: p => { this.p.set(p); this.status.set('ready'); }, error: () => this.status.set('error') });
  }

  price(v: number | null | undefined): string { return v ? formatPrice(v) : '₹ 0'; }
  tel(): string { return telLink(this.p()?.agent.phone); }
  wa(): string { const a = this.p()!.agent; return whatsappLink(a.whatsApp ?? a.phone, `Hi ${a.fullName},`); }
  mail(): string { return mailLink(this.p()?.agent.email); }
  readonly salesLabels = computed(() => this.p()?.monthlySales.map(m => m.month) ?? []);
  readonly salesSeries = computed(() => [{ name: 'Sales value', values: this.p()?.monthlySales.map(m => m.value) ?? [] }]);
}
