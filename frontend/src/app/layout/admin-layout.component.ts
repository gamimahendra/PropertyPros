import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { DataChanges } from '../core/services/api.service';
import { catchError, filter, of, switchMap, timer, map } from 'rxjs';
import { BrandComponent } from '../shared/components/brand.component';
import { IconComponent } from '../shared/components/icon.component';
import { AvatarComponent } from '../shared/components/ui.components';
import { AuthService, Permission } from '../core/services/auth.service';
import { AdminApi, FollowUpApi } from '../core/services/data.services';
import { AppNotification } from '../core/models/models';
import { timeAgo } from '../core/utils/format';
import { safeStorage } from '../core/utils/storage';

interface NavItem { label: string; icon: string; link: string; permission: Permission; }
const READ_KEY = 'pp.notifications.read';

@Component({
  selector: 'app-admin-layout',
  imports: [BrandComponent, RouterOutlet, RouterLink, IconComponent, AvatarComponent],
  templateUrl: './admin-layout.component.html',
  styleUrl: './admin-layout.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AdminLayoutComponent {
  readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly followUps = inject(FollowUpApi);
  private readonly store = inject(DataChanges);
  private readonly admin = inject(AdminApi);

  readonly collapsed = signal(safeStorage.get('pp.sidebar') === 'collapsed');
  readonly mobileOpen = signal(false);
  readonly userMenu = signal(false);
  readonly bellOpen = signal(false);
  readonly search = signal('');

  private readonly allNav: NavItem[] = [
    { label: 'Dashboard', icon: 'dashboard', link: '/admin/dashboard', permission: 'dashboard' },
    { label: 'Properties', icon: 'building', link: '/admin/properties', permission: 'properties.view' },
    { label: 'Add Property', icon: 'plus', link: '/admin/properties/new', permission: 'properties.edit' },
    { label: 'Leads', icon: 'funnel', link: '/admin/leads', permission: 'leads' },
    { label: 'Customers', icon: 'users', link: '/admin/customers', permission: 'customers' },
    { label: 'Site Visits', icon: 'calendar-check', link: '/admin/site-visits', permission: 'visits' },
    { label: 'Follow-ups', icon: 'phone', link: '/admin/follow-ups', permission: 'followups' },
    { label: 'Agents', icon: 'user-check', link: '/admin/agents', permission: 'agents.view' },
    { label: 'Reports', icon: 'chart', link: '/admin/reports', permission: 'reports' },
    { label: 'Settings', icon: 'settings', link: '/admin/settings', permission: 'settings' },
  ];
  readonly nav = computed(() => { this.auth.role(); return this.allNav.filter(n => this.auth.can(n.permission)); });
  readonly bottomNav = computed(() => this.nav().filter(n => ['Dashboard', 'Leads', 'Site Visits', 'Follow-ups'].includes(n.label)));

  /** Follow-up reminders — refreshed after every save, and every 2 minutes so "overdue" stays accurate. */
  readonly summary = toSignal(
    toObservable(this.store.changes).pipe(switchMap(() => timer(0, 120_000)), switchMap(() => this.followUps.summary().pipe(catchError(() => of(null))))),
    { initialValue: null }
  );
  readonly alerts = computed(() => (this.summary()?.overdue ?? 0) + (this.summary()?.today ?? 0));

  /** In-app notifications (no email / SMS / push). Read state is remembered in this browser. */
  readonly notifications = toSignal(
    toObservable(this.store.changes).pipe(switchMap(() => timer(0, 120_000)), switchMap(() => this.admin.notifications().pipe(catchError(() => of([] as AppNotification[]))))),
    { initialValue: [] as AppNotification[] }
  );
  readonly readIds = signal<string[]>(safeStorage.getJson<string[]>(READ_KEY, []));
  readonly unread = computed(() => this.notifications().filter(n => !this.readIds().includes(n.id)).length);
  isRead(n: AppNotification): boolean { return this.readIds().includes(n.id); }
  markRead(n: AppNotification): void { if (!this.isRead(n)) this.saveRead([...this.readIds(), n.id]); }
  markAllRead(): void { this.saveRead([...new Set([...this.readIds(), ...this.notifications().map(n => n.id)])]); }
  private saveRead(ids: string[]): void { const keep = ids.slice(-300); this.readIds.set(keep); safeStorage.setJson(READ_KEY, keep); }
  ago(iso: string): string { return timeAgo(iso); }

  private readonly url = toSignal(this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(e => (e as NavigationEnd).urlAfterRedirects)), { initialValue: this.router.url });
  readonly pageTitle = computed(() => [...this.allNav].sort((a, b) => b.link.length - a.link.length).find(n => this.url().startsWith(n.link))?.label ?? (this.url().startsWith('/admin/profile') ? 'My Profile' : 'Admin'));

  /** "Add Property" is active only on the create form; "Properties" on the list, view and edit pages. */
  isActive(n: NavItem): boolean {
    const path = this.url().split(/[?#]/)[0]!;
    if (n.link === '/admin/properties') return path.startsWith('/admin/properties') && !path.startsWith('/admin/properties/new');
    return path === n.link || path.startsWith(n.link + '/');
  }

  /** Breadcrumb trail derived from the URL: Dashboard › Properties › Edit. */
  readonly crumbs = computed(() => {
    const path = this.url().split(/[?#]/)[0]!.split('/').filter(Boolean).slice(1);
    const out: { label: string; link: string | null }[] = [{ label: 'Admin', link: '/admin/dashboard' }];
    if (!path.length || path[0] === 'dashboard') return [...out, { label: 'Dashboard', link: null }];
    const section = this.allNav.find(n => n.link === '/admin/' + path[0]);
    if (!section && path[0] !== 'profile') return [...out, { label: 'Page not found', link: null }];
    out.push({ label: section?.label ?? 'My Profile', link: path.length > 1 ? '/admin/' + path[0] : null });
    if (path[1] === 'new') out.push({ label: path[0] === 'properties' ? 'Add Property' : 'Add New', link: null });
    else if (path[1]) {
      const singular: Record<string, string> = { Properties: 'Property', Leads: 'Lead', Customers: 'Customer', Agents: 'Agent', 'Site Visits': 'Visit' };
      const single = singular[section?.label ?? ''] ?? 'Record';
      out.push({ label: `${single} #${path[1]}`, link: path[2] ? `/admin/${path[0]}/${path[1]}` : null });
      if (path[2] === 'edit') out.push({ label: 'Edit', link: null });
    }
    return out;
  });

  constructor() {
    this.router.events.pipe(filter(e => e instanceof NavigationEnd)).subscribe(() => {
      this.mobileOpen.set(false);
      this.userMenu.set(false);
      this.bellOpen.set(false);
    });
  }

  toggleSidebar(): void {
    if (typeof window !== 'undefined' && window.innerWidth <= 1024) { this.mobileOpen.set(!this.mobileOpen()); return; }
    this.collapsed.set(!this.collapsed());
    safeStorage.set('pp.sidebar', this.collapsed() ? 'collapsed' : 'expanded');
  }

  globalSearch(): void {
    const q = this.search().trim();
    if (!q) return;
    const target = /^pp-?\d+/i.test(q) && this.auth.can('properties.view') ? '/admin/properties' : '/admin/leads';
    this.router.navigate([target], { queryParams: { q } });
    this.search.set('');
  }

  logout(): void { this.auth.logout(); }
}
