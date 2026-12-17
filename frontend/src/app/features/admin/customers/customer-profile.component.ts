import { ChangeDetectionStrategy, Component, ViewChild, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { IconComponent } from '../../../shared/components/icon.component';
import { AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, StatusBadgeComponent } from '../../../shared/components/ui.components';
import { PropertyCardComponent } from '../../../shared/components/property-card.component';
import { CustomerFormDialogComponent } from '../shared/customer-form-dialog.component';
import { LeadFormDialogComponent } from '../shared/lead-form-dialog.component';
import { VisitFormDialogComponent } from '../shared/visit-form-dialog.component';
import { FollowUpDialogComponent } from '../shared/follow-up-dialog.component';
import { problemMessage } from '../../../core/utils/errors';
import { CustomerApi } from '../../../core/services/data.services';
import { DataChanges } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';
import { ConfirmService, NotifyService, SeoService } from '../../../core/services/ui.services';
import { CustomerProfile } from '../../../core/models/models';
import { PROPERTY_TYPE_LABELS, formatPrice, mailLink, telLink, whatsappLink } from '../../../core/utils/format';

@Component({
  selector: 'app-customer-profile',
  imports: [RouterLink, DatePipe, IconComponent, AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, StatusBadgeComponent,
    PropertyCardComponent, CustomerFormDialogComponent, LeadFormDialogComponent, VisitFormDialogComponent, FollowUpDialogComponent],
  templateUrl: './customer-profile.component.html',
  styles: [`
    .back{display:inline-flex;gap:6px;align-items:center;font-size:var(--pp-text-sm);font-weight:600;color:var(--pp-ink-500);margin-bottom:12px}
    .cp-head{display:flex;gap:18px;align-items:center;flex-wrap:wrap;padding:20px}
    .cp-head h1{font-size:1.45rem}.cp-head .grow{flex:1;min-width:220px}
    .cp-stats{display:grid;grid-template-columns:repeat(4,1fr);gap:12px;margin:16px 0 20px}
    .cp-stats .panel{padding:14px 16px}
    .props{display:grid;grid-template-columns:repeat(auto-fill,minmax(240px,1fr));gap:14px}
    .clickable{cursor:pointer}
    @media (max-width:760px){.cp-stats{grid-template-columns:repeat(2,1fr)}}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class CustomerProfileComponent {
  private readonly api = inject(CustomerApi);
  readonly auth = inject(AuthService);
  @ViewChild(CustomerFormDialogComponent) editDialog!: CustomerFormDialogComponent;
  @ViewChild(LeadFormDialogComponent) leadDialog!: LeadFormDialogComponent;
  @ViewChild(VisitFormDialogComponent) visitDialog!: VisitFormDialogComponent;
  @ViewChild(FollowUpDialogComponent) followDialog!: FollowUpDialogComponent;
  private readonly confirm = inject(ConfirmService);
  private readonly notify = inject(NotifyService);
  private readonly router = inject(Router);

  readonly id = input.required<string>();
  readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  readonly p = signal<CustomerProfile | null>(null);
  readonly tab = signal<'activity' | 'enquiries' | 'visits' | 'followups' | 'properties'>('activity');

  readonly info = computed(() => {
    const c = this.p()?.customer;
    if (!c) return [];
    return [
      ['Phone', c.phone], ['Alternate', c.alternatePhone], ['Email', c.email], ['City', c.city], ['Requirement', c.requirement],
      ['Budget', c.budgetMin || c.budgetMax ? `${c.budgetMin ? formatPrice(c.budgetMin) : '—'} – ${c.budgetMax ? formatPrice(c.budgetMax) : '—'}` : null],
      ['Preferred locations', c.preferredLocation], ['Interested types', c.preferredPropertyTypes.map(t => PROPERTY_TYPE_LABELS[t]).join(', ') || null],
      ['BHK', c.preferredBhk ? `${c.preferredBhk} BHK` : null], ['Source', c.source], ['Agent', c.assignedAgentName], ['Customer since', new Date(c.createdDate).toLocaleDateString('en-IN', { dateStyle: 'medium' })],
    ].filter(r => r[1]).map(r => ({ k: r[0]!, v: r[1]! }));
  });
  readonly pendingFollowUps = computed(() => (this.p()?.followUps ?? []).filter(f => f.status === 'Pending').length);

  constructor() {
    inject(SeoService).set({ title: 'Customer', noIndex: true });
    const store = inject(DataChanges);
    effect(() => { const id = Number(this.id()); store.changes(); untracked(() => this.load(id)); });
  }

  load(id = Number(this.id())): void {
    if (!this.p()) this.status.set('loading');
    this.api.profile(id).subscribe({ next: p => { this.p.set(p); this.status.set('ready'); }, error: () => this.status.set('error') });
  }

  async remove(): Promise<void> {
    const c = this.p()!.customer;
    if (!(await this.confirm.confirm({ title: 'Delete customer?', message: `Delete ${c.fullName}? Their pending follow-ups and scheduled visits are cancelled. Customers with open leads cannot be deleted.`, confirmText: 'Delete customer', danger: true }))) return;
    this.api.delete(c.id).subscribe({ next: () => { this.notify.success('Customer deleted'); this.router.navigate(['/admin/customers']); }, error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }

  tel(): string { return telLink(this.p()?.customer.phone); }
  wa(): string { const c = this.p()!.customer; return whatsappLink(c.phone, `Hi ${c.fullName}, this is ${this.auth.user()?.fullName ?? ''} from PropertyPro.`); }
  mail(): string { return mailLink(this.p()?.customer.email); }
  price(v: number | null): string { return v ? formatPrice(v, { short: true }) : '—'; }
}
