import { ChangeDetectionStrategy, Component, ViewChild, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { IconComponent } from '../../../shared/components/icon.component';
import { AvatarComponent, ErrorStateComponent, LoadingStateComponent, StatusBadgeComponent } from '../../../shared/components/ui.components';
import { BarListComponent, ColumnChartComponent, DonutChartComponent } from '../../../shared/components/charts.component';
import { ImgFallbackDirective } from '../../../shared/components/property-card.component';
import { LeadFormDialogComponent } from '../shared/lead-form-dialog.component';
import { VisitFormDialogComponent } from '../shared/visit-form-dialog.component';
import { FollowUpDialogComponent } from '../shared/follow-up-dialog.component';
import { CustomerFormDialogComponent } from '../shared/customer-form-dialog.component';
import { AdminApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { SeoService } from '../../../core/services/ui.services';
import { DashboardPeriod, FollowUp, Kpi } from '../../../core/models/models';
import { LEAD_STATUS_LABELS, formatPrice, imageUrl, listingPrice, telLink, timeAgo, whatsappLink } from '../../../core/utils/format';
import { loadOnChange } from '../shared/admin-helpers';

@Component({
  selector: 'app-dashboard',
  imports: [RouterLink, DatePipe, IconComponent, AvatarComponent, ErrorStateComponent, LoadingStateComponent, StatusBadgeComponent,
    ColumnChartComponent, DonutChartComponent, BarListComponent, ImgFallbackDirective, LeadFormDialogComponent, VisitFormDialogComponent, FollowUpDialogComponent, CustomerFormDialogComponent],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class DashboardComponent {
  readonly auth = inject(AuthService);
  private readonly api = inject(AdminApi);
  @ViewChild(LeadFormDialogComponent) leadDialog!: LeadFormDialogComponent;
  @ViewChild(VisitFormDialogComponent) visitDialog!: VisitFormDialogComponent;
  @ViewChild(FollowUpDialogComponent) followDialog!: FollowUpDialogComponent;
  @ViewChild(CustomerFormDialogComponent) customerDialog!: CustomerFormDialogComponent;

  readonly periods: { id: DashboardPeriod; name: string }[] = [
    { id: 'today', name: 'Today' }, { id: 'week', name: 'Last 7 days' }, { id: 'month', name: 'Last 30 days' },
    { id: 'quarter', name: 'Last 90 days' }, { id: 'year', name: 'Last 12 months' }
  ];
  readonly period = signal<DashboardPeriod>('month');
  readonly state = loadOnChange(this.period, p => this.api.dashboard(p));
  readonly data = computed(() => this.state().data);
  readonly labels = LEAD_STATUS_LABELS;
  readonly greeting = (() => { const h = new Date().getHours(); return h < 12 ? 'Good morning' : h < 17 ? 'Good afternoon' : 'Good evening'; })();
  readonly trendLabels = computed(() => this.data()?.leadsTrend.map(t => t.label) ?? []);
  readonly trendSeries = computed(() => {
    const t = this.data()?.leadsTrend ?? [];
    return [{ name: 'New leads', values: t.map(x => x.leads) }, { name: 'Converted', values: t.map(x => x.converted) }];
  });
  readonly pipelineMax = computed(() => Math.max(1, ...(this.data()?.pipeline ?? []).map(p => p.count)));
  readonly openPipeline = computed(() => (this.data()?.pipeline ?? []).filter(p => p.status !== 'Lost'));

  constructor() { inject(SeoService).set({ title: 'Dashboard', noIndex: true }); }

  setPeriod(e: Event): void { this.period.set((e.target as HTMLSelectElement).value as DashboardPeriod); }
  kpiValue(k: Kpi): string { return k.format === 'currency' ? formatPrice(k.value) : k.format === 'percent' ? k.value + '%' : k.value.toLocaleString('en-IN'); }
  img(u: string | null): string { return imageUrl(u, 200); }
  price(p: { price: number; purpose: 'Sale' | 'Rent' }): string { return listingPrice(p); }
  ago(d: string): string { return timeAgo(d); }
  tel(p: string): string { return telLink(p); }
  wa(f: FollowUp): string { return whatsappLink(f.customerPhone, `Hi ${f.customerName}, this is ${this.auth.user()?.fullName ?? ''} from PropertyPro.`); }
  money(v: number): string { return formatPrice(v); }
  entityIcon(e: string): string { return ({ property: 'building', lead: 'funnel', customer: 'user', visit: 'calendar-check', followUp: 'clock', agent: 'user-check', settings: 'settings' } as Record<string, string>)[e] ?? 'activity'; }
  typeIcon(t: string): string { return t === 'WhatsApp' ? 'whatsapp' : t === 'Email' ? 'mail' : t === 'Meeting' ? 'users' : 'phone'; }
}
