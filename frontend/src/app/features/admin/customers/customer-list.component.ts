import { ChangeDetectionStrategy, Component, ViewChild, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IconComponent } from '../../../shared/components/icon.component';
import {
  AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, SortHeaderComponent, StatusBadgeComponent, TableFooterComponent
} from '../../../shared/components/ui.components';
import { CustomerFormDialogComponent } from '../shared/customer-form-dialog.component';
import { CustomerApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { ConfirmService, NotifyService, SeoService } from '../../../core/services/ui.services';
import { CustomerItem, CustomerType, LeadSource } from '../../../core/models/models';
import { PROPERTY_TYPE_LABELS, formatPrice, telLink, timeAgo, whatsappLink } from '../../../core/utils/format';
import { problemMessage } from '../../../core/utils/errors';
import { OPTS, loadOnChange } from '../shared/admin-helpers';

@Component({
  selector: 'app-customer-list',
  imports: [RouterLink, IconComponent, AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent,
    SortHeaderComponent, StatusBadgeComponent, TableFooterComponent, CustomerFormDialogComponent],
  template: `
    <div class="admin-page">
      <app-page-header title="Customers" subtitle="Buyers, sellers, tenants, landlords and investors.">
        <button type="button" class="btn btn--primary" (click)="dialog.open()"><app-icon name="user-plus" [size]="16" /> Add Customer</button>
      </app-page-header>
      <nav class="pill-tabs tabs-card" aria-label="Customer type">
        @for (t of typeTabs; track t.label) { <button type="button" [class.is-active]="type() === t.id" [attr.aria-pressed]="type() === t.id" (click)="set(type, t.id)">{{ t.label }}</button> }
      </nav>
      <div class="filter-bar">
        <div class="input-icon grow"><app-icon name="search" [size]="16" />
          <input class="input input--sm" type="search" placeholder="Search name, phone or email…" (input)="onSearch($any($event.target).value)" aria-label="Search customers" /></div>
        <select class="select select--sm" style="width:160px" aria-label="Source" (change)="set(source, $any($event.target).value || null)">
          <option value="">All sources</option>@for (o of opts.leadSource; track o.id) { <option [value]="o.id">{{ o.name }}</option> }
        </select>
      </div>
      <div class="panel">
        @if (state().status === 'error') { <app-error-state title="Could not load customers" /> }
        @else if (!state().data) { <div class="panel__body"><app-loading-state variant="rows" [count]="6" /></div> }
        @else if (state().data!.items.length === 0) {
          <app-empty-state icon="users" title="No customers found" message="Try another search, or add a customer.">
            <button type="button" class="btn btn--primary btn--sm" (click)="dialog.open()">Add Customer</button>
          </app-empty-state>
        } @else {
          <div class="scroll-x" [class.is-loading]="state().status === 'loading'">
            <table class="table rtable">
              <thead><tr>
                <th><app-sort-header field="fullName" label="Name" [sort]="sort()" (sortChange)="sort.set($event)" /></th>
                <th>Phone</th><th>Type</th><th>Preferences</th>
                <th><app-sort-header field="enquiryCount" label="Enquiries" [sort]="sort()" (sortChange)="sort.set($event)" /></th>
                <th><app-sort-header field="lastActivityDate" label="Last activity" [sort]="sort()" (sortChange)="sort.set($event)" /></th>
                @if (!auth.hasRole('Agent')) { <th>Agent</th> }
                <th><span class="sr-only">Actions</span></th>
              </tr></thead>
              <tbody>
                @for (c of state().data!.items; track c.id) {
                  <tr>
                    <td data-label="Name"><a class="cell-flex" [routerLink]="['/admin/customers', c.id]" style="color:inherit"><app-avatar [name]="c.fullName" size="sm" />
                      <div><div class="cell-main">{{ c.fullName }}</div><div class="cell-sub">{{ c.email || c.city || '—' }}</div></div></a></td>
                    <td data-label="Phone" class="nowrap">{{ c.phone }}</td>
                    <td data-label="Type"><app-status-badge kind="customer" [value]="c.customerType" /></td>
                    <td data-label="Preferences"><div class="truncate" style="max-width:260px">{{ typesText(c) || c.requirement || '—' }}</div>
                      <div class="cell-sub truncate" style="max-width:260px">{{ budget(c) }}{{ c.preferredLocation ? (budget(c) ? ' · ' : '') + c.preferredLocation : '' }}</div></td>
                    <td data-label="Enquiries" style="text-align:center">{{ c.enquiryCount }}</td>
                    <td data-label="Last activity" class="nowrap">{{ ago(c.lastActivityDate) }}</td>
                    @if (!auth.hasRole('Agent')) { <td data-label="Agent">{{ c.assignedAgentName ?? '—' }}</td> }
                    <td class="actions"><div class="row-actions">
                      <a class="icon-btn icon-btn--sm" [href]="tel(c)" title="Call" aria-label="Call"><app-icon name="phone" [size]="14" /></a>
                      <a class="icon-btn icon-btn--sm" [href]="wa(c)" target="_blank" rel="noopener" title="WhatsApp" aria-label="WhatsApp"><app-icon name="whatsapp" [size]="14" /></a>
                      <a class="icon-btn icon-btn--sm" [routerLink]="['/admin/customers', c.id]" title="View" aria-label="View customer"><app-icon name="eye" [size]="14" /></a>
                      <button type="button" class="icon-btn icon-btn--sm" title="Edit" aria-label="Edit customer" (click)="edit(c)"><app-icon name="edit" [size]="14" /></button>
                      @if (auth.can('customers.delete')) { <button type="button" class="icon-btn icon-btn--sm" title="Delete" aria-label="Delete" (click)="remove(c)"><app-icon name="trash" [size]="14" /></button> }
                    </div></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <app-table-footer [page]="state().data!.page" [pageSize]="pageSize()" [total]="state().data!.totalCount" (pageChange)="page.set($event)" (pageSizeChange)="pageSize.set($event); page.set(1)" />
        }
      </div>
    </div>
    <app-customer-form-dialog />`,
  styles: [`.tabs-card{margin-bottom:16px;background:#fff;border:1px solid var(--pp-border);border-radius:var(--pp-radius-md);padding:0 8px}
    .truncate{white-space:nowrap;overflow:hidden;text-overflow:ellipsis}.nowrap{white-space:nowrap}.is-loading{opacity:.6}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class CustomerListComponent {
  private readonly api = inject(CustomerApi);
  private readonly notify = inject(NotifyService);
  private readonly confirm = inject(ConfirmService);
  readonly auth = inject(AuthService);
  @ViewChild(CustomerFormDialogComponent) dialog!: CustomerFormDialogComponent;
  readonly opts = OPTS;

  readonly q = signal('');
  readonly type = signal<CustomerType | null>(null);
  readonly source = signal<LeadSource | null>(null);
  readonly sort = signal('-lastActivityDate');
  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly typeTabs = [{ id: null as CustomerType | null, label: 'All' }, ...OPTS.customerType.map(o => ({ id: o.id as CustomerType | null, label: o.name + 's' }))];
  readonly state = loadOnChange(computed(() => ({ q: this.q(), type: this.type(), source: this.source(), sort: this.sort(), page: this.page(), pageSize: this.pageSize() })),
    p => this.api.list(p));

  constructor() { inject(SeoService).set({ title: 'Customers', noIndex: true }); }

  set<T>(s: { set(v: T): void }, v: T): void { s.set(v); this.page.set(1); }
  private timer?: ReturnType<typeof setTimeout>;
  onSearch(v: string): void { clearTimeout(this.timer); this.timer = setTimeout(() => this.set(this.q, v), 250); }

  async remove(c: CustomerItem): Promise<void> {
    if (!(await this.confirm.confirm({ title: 'Delete customer?', message: `Delete ${c.fullName}? Customers with open leads cannot be deleted.`, confirmText: 'Delete', danger: true }))) return;
    this.api.delete(c.id).subscribe({ next: () => this.notify.success('Customer deleted'), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }

  budget(c: CustomerItem): string {
    if (c.budgetMin && c.budgetMax) return `${formatPrice(c.budgetMin, { short: true })} – ${formatPrice(c.budgetMax, { short: true })}`;
    return c.budgetMax || c.budgetMin ? 'Budget ' + formatPrice((c.budgetMax ?? c.budgetMin)!, { short: true }) : '';
  }
  typesText(c: CustomerItem): string { return c.preferredPropertyTypes.map(t => PROPERTY_TYPE_LABELS[t]).join(', '); }
  edit(c: CustomerItem): void {
    this.api.get(c.id).subscribe({ next: d => this.dialog.open(d), error: e => this.notify.error(problemMessage(e) ?? 'Could not open the customer') });
  }
  ago(d: string | null): string { return timeAgo(d); }
  tel(c: CustomerItem): string { return telLink(c.phone); }
  wa(c: CustomerItem): string { return whatsappLink(c.phone, `Hi ${c.fullName}, this is ${this.auth.user()?.fullName ?? ''} from PropertyPro.`); }
}
