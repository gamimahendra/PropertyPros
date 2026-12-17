import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { IconComponent } from '../shared/components/icon.component';
import { EnquiryDialogComponent } from '../shared/components/enquiry-dialog.component';
import { CompareBarComponent } from '../shared/components/compare-bar.component';
import { SiteHeaderComponent } from './site-header.component';
import { SiteFooterComponent } from './site-footer.component';
import { COMPANY } from '../core/config/company';
import { whatsappLink } from '../core/utils/format';

/** Shell for every public page: header, routed page, footer and the global helpers (compare bar, enquiry dialog). */
@Component({
  selector: 'app-public-layout',
  imports: [RouterOutlet, IconComponent, EnquiryDialogComponent, CompareBarComponent, SiteHeaderComponent, SiteFooterComponent],
  templateUrl: './public-layout.component.html',
  styleUrl: './public-layout.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PublicLayoutComponent {
  readonly whatsapp = whatsappLink(COMPANY.whatsapp, 'Hi PropertyPro, I am looking for a property.');
}
