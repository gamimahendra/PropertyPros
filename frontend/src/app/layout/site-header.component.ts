import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { IsActiveMatchOptions, NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter } from 'rxjs';
import { BrandComponent } from '../shared/components/brand.component';
import { IconComponent } from '../shared/components/icon.component';
import { FavouritesService, NotifyService } from '../core/services/ui.services';
import { AuthService } from '../core/services/auth.service';
import { COMPANY } from '../core/config/company';
import { initials, telLink } from '../core/utils/format';

interface NavItem { label: string; link: string; query: Record<string, string> | null; match: IsActiveMatchOptions; }
const exact: IsActiveMatchOptions = { paths: 'exact', queryParams: 'ignored', matrixParams: 'ignored', fragment: 'ignored' };
/** Buy / Rent / Commercial are the search page with a preset filter; they light up when that filter is in the URL. */
const withQuery: IsActiveMatchOptions = { paths: 'exact', queryParams: 'subset', matrixParams: 'ignored', fragment: 'ignored' };
const section: IsActiveMatchOptions = { paths: 'subset', queryParams: 'ignored', matrixParams: 'ignored', fragment: 'ignored' };

/** Public website header: brand, main navigation, saved properties, account actions and the mobile menu. */
@Component({
  selector: 'app-site-header',
  imports: [BrandComponent, RouterLink, RouterLinkActive, IconComponent],
  templateUrl: './site-header.component.html',
  styleUrl: './site-header.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SiteHeaderComponent {
  readonly favourites = inject(FavouritesService);
  readonly auth = inject(AuthService);
  private readonly notify = inject(NotifyService);
  readonly company = COMPANY;
  readonly tel = telLink(COMPANY.phone);
  readonly initials = initials;
  readonly menuOpen = signal(false);
  readonly userMenu = signal(false);
  readonly scrolled = signal(false);

  readonly nav: NavItem[] = [
    { label: 'Home', link: '/', query: null, match: exact },
    { label: 'Buy', link: '/properties', query: { purpose: 'Sale' }, match: withQuery },
    { label: 'Rent', link: '/properties', query: { purpose: 'Rent' }, match: withQuery },
    { label: 'Commercial', link: '/properties', query: { category: 'commercial' }, match: withQuery },
    { label: 'Agents', link: '/agents', query: null, match: section },
    { label: 'About Us', link: '/about', query: null, match: section },
    { label: 'Contact', link: '/contact', query: null, match: section },
  ];

  constructor() {
    inject(Router).events.pipe(filter(e => e instanceof NavigationEnd), takeUntilDestroyed())
      .subscribe(() => { this.menuOpen.set(false); this.userMenu.set(false); });
    if (typeof window !== 'undefined') {
      const onScroll = () => this.scrolled.set(window.scrollY > 8);
      window.addEventListener('scroll', onScroll, { passive: true });
      inject(DestroyRef).onDestroy(() => window.removeEventListener('scroll', onScroll));
    }
  }

  logout(): void {
    this.auth.logout(false);
    this.notify.info('You have been signed out.');
  }
}
