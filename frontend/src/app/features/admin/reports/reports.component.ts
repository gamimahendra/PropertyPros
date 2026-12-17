import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, of } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, SortHeaderComponent, TableFooterComponent } from '../../../shared/components/ui.components';
import { BarListComponent, ColumnChartComponent } from '../../../shared/components/charts.component';
import { ActivatedRoute, Router } from '@angular/router';
import { AdminApi } from '../../../core/services/data.services';
import { ReportService } from '../../../core/services/report.service';
import { AuthService } from '../../../core/services/auth.service';
import { NotifyService, SeoService } from '../../../core/services/ui.services';
import { ReportColumn } from '../../../core/models/models';
import { endOfDayIso, formatPrice, toIso } from '../../../core/utils/format';
import { saveBlob, toCsv } from '../../../core/utils/download';
import { toDateInput } from '../../../core/utils/validators';
import { loadOnChange } from '../shared/admin-helpers';
import { COMPANY } from '../../../core/config/company';

type Cell = string | number | null;

@Component({
  selector: 'app-reports',
  imports: [IconComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, SortHeaderComponent, TableFooterComponent, BarListComponent, ColumnChartComponent],
  templateUrl: './reports.component.html',
  styleUrl: './reports.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ReportsComponent {
  private readonly reports = inject(ReportService);
  private readonly admin = inject(AdminApi);
  private readonly notify = inject(NotifyService);
  private readonly router = inject(Router);
  readonly auth = inject(AuthService);

  readonly defs = this.reports.definitions;
  readonly companyName = COMPANY.name;
  readonly agents = toSignal(this.admin.lookups().pipe(catchError(() => of(null))), { initialValue: null });
  readonly key = signal(this.initialKey());
  readonly from = signal(toDateInput(new Date(new Date().getFullYear(), new Date().getMonth() - 5, 1)));
  readonly to = signal(toDateInput(new Date()));
  readonly agentId = signal<number | null>(null);
  readonly search = signal('');
  readonly sort = signal<string | null>(null);
  readonly page = signal(1);
  readonly pageSize = signal(25);

  readonly current = computed(() => this.defs.find(d => d.key === this.key())!);
  readonly state = loadOnChange(computed(() => ({
    key: this.key(), from: this.current().usesDates && this.from() ? toIso(this.from()) : null,
    to: this.current().usesDates && this.to() ? endOfDayIso(this.to()) : null, agentId: this.agentId()
  })), p => this.reports.run(p.key, p));
  readonly result = computed(() => this.state().data);

  /** Search → sort → page, all client-side. */
  readonly filtered = computed(() => {
    const r = this.result();
    if (!r) return [];
    const term = this.search().trim().toLowerCase();
    let rows = term ? r.rows.filter(row => Object.values(row).some(v => v !== null && String(v).toLowerCase().includes(term))) : r.rows;
    const s = this.sort();
    if (s) {
      const desc = s.startsWith('-'), f = desc ? s.slice(1) : s;
      rows = [...rows].sort((a, b) => {
        const x = a[f], y = b[f];
        if (x == null) return 1; if (y == null) return -1;
        const c = typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y), 'en', { numeric: true });
        return desc ? -c : c;
      });
    }
    return rows;
  });
  readonly paged = computed(() => this.filtered().slice((this.page() - 1) * this.pageSize(), this.page() * this.pageSize()));
  /** Small visual for reports that have a natural single measure. */
  readonly chart = computed(() => {
    const r = this.result();
    if (!r) return null;
    const pick: Record<string, [string, string, boolean]> = {
      'lead-pipeline': ['stage', 'leads', false], 'lead-sources': ['source', 'leads', false], 'agent-performance': ['agent', 'sales', true], 'location-inventory': ['locality', 'listings', false],
      'inventory-status': ['status', 'listings', false], 'inventory-type': ['type', 'listings', false], 'sale-vs-rent': ['purpose', 'listings', false],
      'visit-status': ['status', 'visits', false], 'conversion-summary': ['group', 'converted', false]
    };
    const p = pick[r.key];
    if (!p) return null;
    return { money: p[2], data: r.rows.map(row => ({ label: String(row[p[0]] ?? ''), value: Number(row[p[1]] ?? 0) })).filter(d => d.value > 0).slice(0, 8) };
  });
  /** Column chart for the monthly trend report. */
  readonly trend = computed(() => {
    const r = this.result();
    if (!r || r.key !== 'monthly-enquiries') return null;
    return { labels: r.rows.map(x => String(x['month']).replace(/ \d{4}$/, '')), series: [
      { name: 'New enquiries', values: r.rows.map(x => Number(x['enquiries'] ?? 0)) }, { name: 'Converted', values: r.rows.map(x => Number(x['converted'] ?? 0)) }] };
  });

  constructor() { inject(SeoService).set({ title: 'Reports', noIndex: true }); }

  private initialKey(): string {
    const k = inject(ActivatedRoute).snapshot.queryParamMap.get('r');
    return this.reports.definitions.some(d => d.key === k) ? k! : 'inventory-status';
  }

  select(k: string): void { this.key.set(k); this.router.navigate([], { queryParams: { r: k }, replaceUrl: true }); this.search.set(''); this.sort.set(null); this.page.set(1); }
  sel(e: Event): string { return (e.target as HTMLInputElement).value; }

  fmt(c: ReportColumn, v: Cell): string {
    if (v === null || v === undefined || v === '') return '—';
    if (c.format === 'currency') return formatPrice(Number(v));
    if (c.format === 'percent') return `${v}%`;
    if (c.dataType === 'date') return new Date(String(v)).toLocaleDateString('en-IN', { dateStyle: 'medium' });
    if (c.dataType === 'datetime') return new Date(String(v)).toLocaleString('en-IN', { dateStyle: 'medium', timeStyle: 'short' });
    if (c.dataType === 'number') return Number(v).toLocaleString('en-IN');
    return String(v);
  }

  /** CSV (opens in Excel / Google Sheets / LibreOffice). Exports the filtered + sorted rows. */
  csv(): void {
    const r = this.result();
    if (!r) return;
    const rows = this.filtered().map(row => r.columns.map(c => {
      const v = row[c.field];
      if (v == null) return '';
      if (c.dataType === 'date' || c.dataType === 'datetime') return new Date(String(v)).toLocaleString('en-IN');
      return v;
    }));
    saveBlob(toCsv(r.columns.map(c => c.caption), rows), `${r.key}-${toDateInput(new Date())}.csv`);
    this.notify.success(`Exported ${rows.length} rows`);
    this.reports.logExport(r.key, 'csv');
  }

  /** Print / Save as PDF via the browser's print dialog (no PDF library needed). */
  print(): void { const r = this.result(); if (r) this.reports.logExport(r.key, 'print'); window.print(); }
}
