import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, of } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { ImgFallbackDirective } from '../../../shared/components/property-card.component';
import { PublicApi } from '../../../core/services/data.services';
import { SeoService } from '../../../core/services/ui.services';
import { COMPANY } from '../../../core/config/company';
import { ABOUT_IMAGE } from '../../../core/config/media';
import { imageUrl } from '../../../core/utils/format';

@Component({
  selector: 'app-about',
  imports: [RouterLink, IconComponent, ImgFallbackDirective],
  template: `
    <section class="page-hero">
      <div class="container">
        <nav class="crumbs"><a routerLink="/">Home</a><app-icon name="chevron-right" [size]="12" /><span>About</span></nav>
        <h1>About PropertyPro</h1>
        <p>We help families, investors and businesses in Ahmedabad buy, sell and rent property with complete transparency.</p>
      </div>
    </section>
    <div class="container sec">
      <div class="two-col">
        <div>
          <span class="eyebrow">Our story</span>
          <h2 style="margin:10px 0 14px">A real-estate partner you can actually trust</h2>
          <p>{{ company.name }} started in {{ startYear }} with a simple idea: every listing should be real, every price should be honest and every customer should have one accountable advisor from the first call to the final agreement.</p>
          <p>Today our team of verified agents covers {{ stats()?.localities ?? 'all major' }} localities across west and north Ahmedabad — from Bopal and Shela to SG Highway, Prahlad Nagar, Gota and Chandkheda — with {{ stats()?.propertiesListed ?? 'hundreds of' }} listings on our platform.</p>
          <div class="about-stats">
            <div><strong>{{ company.happyClients }}</strong><span>Happy clients</span></div>
            <div><strong>{{ company.yearsInBusiness }}+</strong><span>Years</span></div>
            <div><strong>{{ stats()?.verifiedAgents ?? '—' }}</strong><span>Verified agents</span></div>
          </div>
        </div>
        <img class="rounded-img" [src]="img" alt="Modern home exterior" appImgFallback loading="lazy" />
      </div>

      <h2 style="margin:56px 0 20px">What we stand for</h2>
      <div class="feature-grid">
        @for (v of values; track v.title) {
          <div class="card feature"><span class="feature__icon"><app-icon [name]="v.icon" [size]="22" /></span><h3>{{ v.title }}</h3><p>{{ v.text }}</p></div>
        }
      </div>

      <div class="card card--pad about-cta">
        <div><h3>Ready to find your next property?</h3><p class="muted">Browse verified listings or talk to an advisor today.</p></div>
        <div class="row"><a routerLink="/properties" class="btn btn--accent">Browse Properties</a><a routerLink="/contact" class="btn btn--outline">Contact Us</a></div>
      </div>
    </div>`,
  styleUrl: './info-pages.scss',
  styles: [`
    .about-stats{display:flex;gap:28px;margin-top:20px;flex-wrap:wrap}
    .about-stats strong{display:block;font:800 1.8rem/1.1 var(--pp-font-heading);color:var(--pp-navy-900)}
    .about-stats span{color:var(--pp-ink-500);font-size:var(--pp-text-sm)}
    .about-cta{display:flex;justify-content:space-between;align-items:center;gap:16px;flex-wrap:wrap;margin-top:40px}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AboutComponent {
  readonly company = COMPANY;
  readonly startYear = new Date().getFullYear() - COMPANY.yearsInBusiness;
  readonly img = imageUrl(ABOUT_IMAGE, 900);
  readonly stats = toSignal(inject(PublicApi).stats().pipe(catchError(() => of(null))), { initialValue: null });
  readonly values = [
    { icon: 'shield-check', title: 'Verified listings', text: 'Ownership, approvals and pricing are checked before a property goes live. Verified badges mean exactly that.' },
    { icon: 'rupee', title: 'Honest pricing', text: 'We advise on fair market value using recent transactions — no inflated asking prices or hidden charges.' },
    { icon: 'handshake', title: 'One accountable advisor', text: 'A single agent owns your requirement end-to-end: shortlisting, site visits, negotiation and paperwork.' },
    { icon: 'clock', title: 'Fast responses', text: 'Every website enquiry gets a call-back within business hours, tracked in our CRM so nothing slips.' },
    { icon: 'file-text', title: 'Paperwork handled', text: 'Agreements, registration, home-loan coordination and rental documentation handled by our team.' },
    { icon: 'users', title: 'Local expertise', text: 'Our agents live and work in the neighbourhoods they advise on — schools, traffic, upcoming projects.' },
  ];

  constructor() {
    inject(SeoService).set({ title: 'About Us', description: 'PropertyPro is an Ahmedabad real-estate agency offering verified listings, honest pricing and end-to-end support.', url: '/about' });
  }
}
