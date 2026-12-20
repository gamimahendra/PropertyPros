import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { BrandComponent } from '../shared/components/brand.component';
import { IconComponent } from '../shared/components/icon.component';
import { COMPANY } from '../core/config/company';
import { telLink } from '../core/utils/format';

/** Public website footer: brand, navigation, contact details and social links. */
@Component({
  selector: 'app-site-footer',
  imports: [BrandComponent, RouterLink, IconComponent],
  templateUrl: './site-footer.component.html',
  styleUrl: './site-footer.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SiteFooterComponent {
  readonly company = COMPANY;
  readonly year = new Date().getFullYear();
  readonly tel = telLink(COMPANY.phone);
  readonly social = [
    { label: 'Facebook', url: COMPANY.social.facebook }, { label: 'Instagram', url: COMPANY.social.instagram },
    { label: 'LinkedIn', url: COMPANY.social.linkedin }, { label: 'YouTube', url: COMPANY.social.youtube }
  ];
}
