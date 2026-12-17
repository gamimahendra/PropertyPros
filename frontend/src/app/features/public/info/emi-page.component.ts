import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IconComponent } from '../../../shared/components/icon.component';
import { EmiCalculatorComponent } from '../../../shared/components/emi-calculator.component';
import { EnquiryDialogService } from '../../../shared/components/enquiry-dialog.service';
import { SeoService } from '../../../core/services/ui.services';

@Component({
  selector: 'app-emi-page',
  imports: [RouterLink, IconComponent, EmiCalculatorComponent],
  template: `
    <section class="page-hero">
      <div class="container">
        <nav class="crumbs"><a routerLink="/">Home</a><app-icon name="chevron-right" [size]="12" /><span>EMI Calculator</span></nav>
        <h1>Home Loan EMI Calculator</h1>
        <p>Estimate your monthly instalment, total interest and the down payment you need before you shortlist homes.</p>
      </div>
    </section>
    <div class="container sec">
      <div class="emi-page">
        <div class="card form-card"><app-emi-calculator [propertyPrice]="6500000" (talkToAgent)="dialog.open('callback')" /></div>
        <div class="stack">
          <div class="card feature">
            <span class="feature__icon"><app-icon name="info" [size]="20" /></span>
            <h3 style="font-size:1rem">How EMI is calculated</h3>
            <p>EMI = P × r × (1 + r)<sup>n</sup> / ((1 + r)<sup>n</sup> − 1), where P is the loan amount, r the monthly interest rate and n the number of monthly instalments.</p>
          </div>
          <div class="card feature">
            <span class="feature__icon"><app-icon name="percent" [size]="20" /></span>
            <h3 style="font-size:1rem">Typical numbers</h3>
            <ul><li>Banks usually fund 75–90% of the property value.</li><li>Home-loan rates typically range 8–10% p.a.</li><li>Keep EMIs under 40–45% of take-home income.</li></ul>
          </div>
          <a routerLink="/properties" [queryParams]="{ purpose: 'Sale' }" class="btn btn--primary btn--block">Find homes in your budget</a>
        </div>
      </div>
    </div>`,
  styleUrl: './info-pages.scss',
  styles: [`.emi-page{display:grid;grid-template-columns:1.3fr 1fr;gap:24px;align-items:start}@media (max-width:900px){.emi-page{grid-template-columns:1fr}}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EmiPageComponent {
  readonly dialog = inject(EnquiryDialogService);
  constructor() {
    inject(SeoService).set({ title: 'Home Loan EMI Calculator', description: 'Calculate your home-loan EMI, total interest and total payment instantly.', url: '/emi-calculator' });
  }
}
