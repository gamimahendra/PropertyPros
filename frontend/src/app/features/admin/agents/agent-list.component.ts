import { ChangeDetectionStrategy, Component, ViewChild, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IconComponent } from '../../../shared/components/icon.component';
import { AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent } from '../../../shared/components/ui.components';
import { AgentFormDialogComponent } from '../shared/agent-form-dialog.component';
import { AgentHandoverDialogComponent } from '../shared/agent-handover-dialog.component';
import { AgentApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { NotifyService, SeoService } from '../../../core/services/ui.services';
import { AgentItem } from '../../../core/models/models';
import { formatPrice, telLink, whatsappLink } from '../../../core/utils/format';
import { problemMessage } from '../../../core/utils/errors';
import { loadOnChange } from '../shared/admin-helpers';

@Component({
  selector: 'app-agent-list',
  imports: [RouterLink, IconComponent, AvatarComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent, PageHeaderComponent, AgentFormDialogComponent, AgentHandoverDialogComponent],
  template: `
    <div class="admin-page">
      <app-page-header title="Agents" subtitle="Team performance, assignments and contact details.">
        <div class="segmented">
          <button type="button" [class.is-active]="filter() === 'active'" [attr.aria-pressed]="filter() === 'active'" (click)="filter.set('active')">Active</button>
          <button type="button" [class.is-active]="filter() === 'inactive'" [attr.aria-pressed]="filter() === 'inactive'" (click)="filter.set('inactive')">Inactive</button>
          <button type="button" [class.is-active]="filter() === 'all'" [attr.aria-pressed]="filter() === 'all'" (click)="filter.set('all')">All</button>
        </div>
        @if (auth.can('agents.manage')) { <button type="button" class="btn btn--primary" (click)="dialog.open()"><app-icon name="user-plus" [size]="16" /> Add Agent</button> }
      </app-page-header>
      <div class="filter-bar">
        <div class="input-icon grow"><app-icon name="search" [size]="16" />
          <input class="input input--sm" type="search" placeholder="Search name, email, phone or specialisation…" (input)="q.set($any($event.target).value)" aria-label="Search agents" /></div>
        <select class="select select--sm" style="width:190px" aria-label="Sort agents" (change)="sort.set($any($event.target).value)">
          <option value="fullName">Name A–Z</option><option value="-conversions">Most deals</option><option value="-salesValue">Highest sales</option>
          <option value="-assignedLeads">Most leads</option><option value="-experienceYears">Most experienced</option>
        </select>
      </div>
      @switch (status()) {
        @case ('loading') { <app-loading-state variant="cards" [count]="6" /> }
        @case ('error') { <div class="panel"><app-error-state /></div> }
        @default {
          <div class="ag-grid">
            @for (a of shown(); track a.id) {
              <div class="panel ag" [class.ag--off]="!a.isActive">
                <div class="ag__top">
                  <app-avatar [name]="a.fullName" [src]="a.photoUrl" size="lg" />
                  <div class="ag__who">
                    <a [routerLink]="['/admin/agents', a.id]" class="ag__name">{{ a.fullName }}</a>
                    <span class="muted text-xs">{{ a.designation }} · {{ a.experienceYears }} yrs</span>
                    <span class="muted text-xs">{{ a.specialization || 'General' }}</span>
                    <span class="row" style="gap:6px">
                      <span class="badge badge--pill" [class.badge--green]="a.isActive" [class.badge--gray]="!a.isActive"><span class="dot"></span>{{ a.isActive ? 'Active' : 'Inactive' }}</span>
                      @if (a.hasLogin) { <span class="badge badge--navy badge--pill"><app-icon name="key" [size]="11" /> Login</span> }
                    </span>
                  </div>
                </div>
                <div class="ag__stats">
                  <div><strong>{{ a.assignedProperties }}</strong><span>Properties</span></div>
                  <div><strong>{{ a.assignedLeads }}</strong><span>Leads</span></div>
                  <div><strong>{{ a.siteVisits }}</strong><span>Visits</span></div>
                  <div><strong>{{ a.conversions }}</strong><span>Deals</span></div>
                </div>
                <div class="ag__sales"><span>Sales value</span><strong>{{ price(a.salesValue) }}</strong></div>
                <div class="ag__actions">
                  <a class="icon-btn icon-btn--sm" [href]="tel(a)" title="Call" [attr.aria-label]="'Call ' + a.fullName"><app-icon name="phone" [size]="14" /></a>
                  <a class="icon-btn icon-btn--sm" [href]="wa(a)" target="_blank" rel="noopener" title="WhatsApp" [attr.aria-label]="'WhatsApp ' + a.fullName"><app-icon name="whatsapp" [size]="14" /></a>
                  <a class="btn btn--soft btn--sm" [routerLink]="['/admin/agents', a.id]">Profile</a>
                  @if (auth.can('agents.manage')) {
                    <button type="button" class="icon-btn icon-btn--sm" title="Edit" [attr.aria-label]="'Edit ' + a.fullName" (click)="dialog.open(a.id)"><app-icon name="edit" [size]="14" /></button>
                    @if (a.isActive) {
                      <button type="button" class="icon-btn icon-btn--sm" title="Deactivate" [attr.aria-label]="'Deactivate ' + a.fullName" (click)="handover.open(a.id, 'deactivate')"><app-icon name="x-circle" [size]="14" /></button>
                    } @else {
                      <button type="button" class="icon-btn icon-btn--sm" title="Reactivate" [attr.aria-label]="'Reactivate ' + a.fullName" (click)="activate(a)"><app-icon name="check-circle" [size]="14" /></button>
                    }
                    <button type="button" class="icon-btn icon-btn--sm" title="Delete" [attr.aria-label]="'Delete ' + a.fullName" (click)="handover.open(a.id, 'delete')"><app-icon name="trash" [size]="14" /></button>
                  }
                </div>
              </div>
            } @empty { <div class="panel" style="grid-column:1/-1"><app-empty-state icon="users" [title]="q() ? 'No agents match your search' : filter() === 'inactive' ? 'No inactive agents' : 'No agents'" /></div> }
          </div>
        }
      }
    </div>
    <app-agent-form-dialog />
    <app-agent-handover-dialog />`,
  styles: [`
    .ag-grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(300px,1fr));gap:18px}
    .ag{padding:18px;display:flex;flex-direction:column;gap:14px}.ag--off{opacity:.7}
    .ag__top{display:flex;gap:14px;align-items:center}.ag__who{display:flex;flex-direction:column;gap:4px;min-width:0}
    .ag__name{font:700 var(--pp-text-md)/1.2 var(--pp-font-heading);color:var(--pp-ink-900)}
    .ag__stats{display:grid;grid-template-columns:repeat(4,1fr);background:var(--pp-ink-50);border-radius:10px;padding:10px 0;text-align:center}
    .ag__stats div{display:flex;flex-direction:column}.ag__stats strong{font:800 1.1rem/1.2 var(--pp-font-heading)}.ag__stats span{font-size:11px;color:var(--pp-ink-500)}
    .ag__sales{display:flex;justify-content:space-between;font-size:var(--pp-text-sm);color:var(--pp-ink-500)}.ag__sales strong{color:var(--pp-green-700)}
    .ag__actions{display:flex;gap:6px;align-items:center}.ag__actions .btn{margin-right:auto}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AgentListComponent {
  private readonly api = inject(AgentApi);
  private readonly notify = inject(NotifyService);
  readonly auth = inject(AuthService);
  @ViewChild(AgentFormDialogComponent) dialog!: AgentFormDialogComponent;
  @ViewChild(AgentHandoverDialogComponent) handover!: AgentHandoverDialogComponent;
  readonly filter = signal<'active' | 'inactive' | 'all'>('active');
  readonly q = signal('');
  readonly sort = signal('fullName');
  private readonly state = loadOnChange(computed(() => ({ q: this.q(), sort: this.sort(), active: this.filter() === 'all' ? null : this.filter() === 'active' })), p => this.api.list(p));
  readonly status = computed(() => (this.state().data ? 'ready' : this.state().status));
  readonly shown = computed(() => this.state().data ?? []);

  constructor() { inject(SeoService).set({ title: 'Agents', noIndex: true }); }

  activate(a: AgentItem): void {
    this.api.activate(a.id).subscribe({ next: () => this.notify.success(`${a.fullName} reactivated`), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }

  price(v: number): string { return v ? formatPrice(v) : '₹ 0'; }
  tel(a: AgentItem): string { return telLink(a.phone); }
  wa(a: AgentItem): string { return whatsappLink(a.whatsApp ?? a.phone, `Hi ${a.fullName},`); }
}
