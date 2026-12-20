import { ChangeDetectionStrategy, Component, ViewChild, computed, inject, input } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom, forkJoin } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, StatusBadgeComponent } from '../../../shared/components/ui.components';
import { PropertyGalleryComponent } from '../../../shared/components/property-gallery.component';
import { LeadFormDialogComponent } from '../shared/lead-form-dialog.component';
import { VisitFormDialogComponent } from '../shared/visit-form-dialog.component';
import { LeadApi, PropertyApi, SiteVisitApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { ConfirmService, NotifyService, SeoService } from '../../../core/services/ui.services';
import { PropertyStatus } from '../../../core/models/models';
import {
  FURNISHING_LABELS, POSSESSION_LABELS, PROPERTY_TYPE_LABELS, formatArea, formatPrice, imageUrl, listingPrice, timeAgo, PROPERTY_STATUS_LABELS } from '../../../core/utils/format';
import { problemMessage } from '../../../core/utils/errors';
import { OPTS, loadOnChange } from '../shared/admin-helpers';

@Component({
  selector: 'app-property-view',
  imports: [RouterLink, DatePipe, IconComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, StatusBadgeComponent,
    PropertyGalleryComponent, LeadFormDialogComponent, VisitFormDialogComponent],
  templateUrl: './property-view.component.html',
  styles: [`
    .pv{display:grid;grid-template-columns:minmax(0,1fr) 360px;gap:20px;align-items:start}
    @media (max-width:1100px){.pv{grid-template-columns:1fr}}
    .pv-price{font:800 1.6rem/1.1 var(--pp-font-heading);color:var(--pp-navy-900)}
    .facts{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:12px}
    @media (max-width:700px){.facts{grid-template-columns:repeat(2,minmax(0,1fr))}}
    .fact{background:var(--pp-ink-50);border-radius:10px;padding:12px}.fact span{display:block;font-size:12px;color:var(--pp-ink-500)}.fact strong{font-size:var(--pp-text-sm)}
    .desc{white-space:pre-line;line-height:1.7;color:var(--pp-ink-700);margin:0}
    .chips{display:flex;flex-wrap:wrap;gap:8px}
    .stat-row{display:grid;grid-template-columns:repeat(3,1fr);gap:10px;text-align:center}
    .stat-row div{background:var(--pp-ink-50);border-radius:10px;padding:10px}.stat-row strong{display:block;font:800 1.3rem var(--pp-font-heading)}.stat-row span{font-size:12px;color:var(--pp-ink-500)}
    .actions{display:grid;gap:8px}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PropertyViewComponent {
  private readonly api = inject(PropertyApi);
  private readonly leads = inject(LeadApi);
  private readonly visits = inject(SiteVisitApi);
  private readonly notify = inject(NotifyService);
  private readonly confirm = inject(ConfirmService);
  private readonly router = inject(Router);
  readonly auth = inject(AuthService);
  @ViewChild(LeadFormDialogComponent) leadDialog!: LeadFormDialogComponent;
  @ViewChild(VisitFormDialogComponent) visitDialog!: VisitFormDialogComponent;

  readonly id = input.required<string>();
  private readonly pid = computed(() => Number(this.id()));
  readonly state = loadOnChange(this.pid, id => forkJoin({
    p: this.api.get(id),
    leads: this.leads.list({ propertyId: id, pageSize: 50 }),
    visits: this.visits.list({ propertyId: id, pageSize: 50, sort: '-visitDate' })
  }));
  readonly d = computed(() => this.state().data?.p ?? null);
  readonly images = computed(() => this.d()?.media.filter(m => m.mediaType === 'Image') ?? []);
  readonly plans = computed(() => this.d()?.media.filter(m => m.mediaType === 'FloorPlan') ?? []);
  readonly facts = computed(() => {
    const p = this.d();
    if (!p) return [];
    return [
      ['Type', PROPERTY_TYPE_LABELS[p.propertyType]], ['Purpose', p.purpose === 'Rent' ? 'For Rent' : 'For Sale'], ['Area', formatArea(p.areaSqFt)],
      ['Carpet', p.carpetAreaSqFt ? formatArea(p.carpetAreaSqFt) : null], ['BHK', p.bhk ? `${p.bhk} BHK` : null], ['Bathrooms', p.bathrooms],
      ['Floor', p.floor != null ? `${p.floor}${p.totalFloors ? ' of ' + p.totalFloors : ''}` : null], ['Parking', p.parking],
      ['Furnishing', p.furnishing ? FURNISHING_LABELS[p.furnishing] : null], ['Possession', POSSESSION_LABELS[p.possession]],
      ['Facing', p.facing], ['Maintenance', p.maintenanceCharges ? formatPrice(p.maintenanceCharges) + '/mo' : null]
    ].filter(f => f[1] !== null && f[1] !== undefined && f[1] !== '').map(f => ({ k: String(f[0]), v: String(f[1]) }));
  });
  readonly opts = OPTS;

  constructor() { inject(SeoService).set({ title: 'Property', noIndex: true }); }

  price(): string { const p = this.d(); return p ? listingPrice(p) : ''; }
  img(u: string): string { return imageUrl(u, 600); }
  ago(d: string): string { return timeAgo(d); }

  setStatus(s: PropertyStatus): void {
    this.api.setStatus(this.pid(), s).subscribe({ next: () => this.notify.success(`Marked ${PROPERTY_STATUS_LABELS[s]}`), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }
  flag(f: 'isVerified' | 'isFeatured'): void {
    const p = this.d()!;
    this.api.setFlag(p.id, f, !p[f]).subscribe({ next: () => this.notify.success('Updated'), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }
  async remove(): Promise<void> {
    const p = this.d()!;
    const impact = await firstValueFrom(this.api.deleteImpact(p.id)).catch(() => ({ openLeads: 0, upcomingVisits: 0 }));
    const extra = impact.upcomingVisits ? ` ${impact.upcomingVisits} scheduled site visit(s) will be cancelled.` : '';
    if (!(await this.confirm.confirm({ title: 'Delete property?', message: `${p.propertyCode} · ${p.title} will be removed from the website, lists and dashboard counts. Linked leads keep their history.${extra}`, confirmText: 'Delete property', danger: true }))) return;
    this.api.delete(p.id).subscribe({ next: r => { this.notify.success(r.cancelledVisits ? `Property deleted · ${r.cancelledVisits} visit(s) cancelled` : 'Property deleted'); this.router.navigate(['/admin/properties']); }, error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }
}
