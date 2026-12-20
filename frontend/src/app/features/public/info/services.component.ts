import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IconComponent } from '../../../shared/components/icon.component';
import { SeoService } from '../../../core/services/ui.services';
import { EnquiryDialogService } from '../../../shared/components/enquiry-dialog.service';

@Component({
  selector: 'app-services',
  imports: [RouterLink, IconComponent],
  template: `
    <section class="page-hero">
      <div class="container">
        <nav class="crumbs"><a routerLink="/">Home</a><app-icon name="chevron-right" [size]="12" /><span>Services</span></nav>
        <h1>Our Services</h1>
        <p>Everything you need to buy, sell, rent or invest in property — handled by one accountable team.</p>
      </div>
    </section>
    <div class="container sec">
      <div class="feature-grid">
        @for (s of services; track s.title) {
          <div class="card feature card--hover">
            <span class="feature__icon"><app-icon [name]="s.icon" [size]="22" /></span>
            <h3>{{ s.title }}</h3>
            <p>{{ s.text }}</p>
            <ul>@for (b of s.points; track b) { <li>{{ b }}</li> }</ul>
            <div class="row mt-1">
              @if (s.link) { <a [routerLink]="s.link.path" [queryParams]="s.link.params" class="btn btn--soft btn--sm">{{ s.link.label }}</a> }
              <button type="button" class="btn btn--outline btn--sm" (click)="dialog.open('callback')">Request Call Back</button>
            </div>
          </div>
        }
      </div>

      <h2 style="margin:56px 0 20px">How it works</h2>
      <div class="steps">
        @for (s of steps; track s.title; let i = $index) {
          <div class="step"><span class="step__n">{{ i + 1 }}</span><h4>{{ s.title }}</h4><p>{{ s.text }}</p></div>
        }
      </div>
    </div>`,
  styleUrl: './info-pages.scss',
  styles: [`
    .steps{display:grid;grid-template-columns:repeat(4,1fr);gap:20px}
    .step{background:#fff;border:1px solid var(--pp-border);border-radius:var(--pp-radius-lg);padding:22px}
    .step__n{width:36px;height:36px;border-radius:50%;background:var(--pp-navy-800);color:#fff;display:grid;place-items:center;font-weight:800;margin-bottom:12px}
    .step h4{margin-bottom:6px}.step p{color:var(--pp-ink-600);font-size:var(--pp-text-sm);margin:0}
    @media (max-width:900px){.steps{grid-template-columns:repeat(2,1fr)}}@media (max-width:520px){.steps{grid-template-columns:1fr}}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ServicesComponent {
  readonly dialog = inject(EnquiryDialogService);
  readonly services = [
    { icon: 'home', title: 'Buy a Home', text: 'Shortlists that match your budget, commute and lifestyle — with verified documents.', points: ['Curated shortlists & site visits', 'Price negotiation', 'Home-loan coordination'], link: { label: 'Browse homes', path: '/properties', params: { purpose: 'Sale' } } },
    { icon: 'key', title: 'Rent a Property', text: 'Furnished and unfurnished homes for families and professionals.', points: ['Same-week move-in options', 'Rental agreement & police verification', 'Deposit guidance'], link: { label: 'Browse rentals', path: '/properties', params: { purpose: 'Rent' } } },
    { icon: 'tag', title: 'Sell Your Property', text: 'Accurate valuation, professional photos and qualified buyers.', points: ['Free valuation', 'Professional photo & video shoot', 'Buyer screening'], link: { label: 'List your property', path: '/list-property', params: {} } },
    { icon: 'briefcase', title: 'Commercial Leasing', text: 'Offices, showrooms and warehouses for growing businesses.', points: ['Plug-and-play offices', 'High-street retail', 'Lease negotiation'], link: { label: 'Commercial listings', path: '/properties', params: { category: 'commercial' } } },
    { icon: 'trending-up', title: 'Investment Advisory', text: 'Plots and pre-launch projects with strong appreciation potential.', points: ['RERA-registered projects', 'Rental-yield analysis', 'Exit planning'], link: { label: 'New projects', path: '/properties', params: { isProject: true } } },
    { icon: 'file-text', title: 'Legal & Documentation', text: 'Title checks, agreements and registration handled end-to-end.', points: ['Title verification', 'Sale deed & registration', 'Stamp duty guidance'], link: null },
  ];
  readonly steps = [
    { title: 'Share your requirement', text: 'Tell us your budget, location and must-haves — online or on a call.' },
    { title: 'Get a curated shortlist', text: 'Your agent shares verified options within 24 hours.' },
    { title: 'Visit & decide', text: 'Guided site visits, comparisons and honest advice.' },
    { title: 'Close with confidence', text: 'Negotiation, loans and paperwork — all handled.' },
  ];
  constructor() {
    inject(SeoService).set({ title: 'Services — Buy, Rent, Sell & Commercial Leasing', description: 'Home buying, rentals, selling, commercial leasing, investment advisory and legal documentation in Ahmedabad.', url: '/services' });
  }
}
