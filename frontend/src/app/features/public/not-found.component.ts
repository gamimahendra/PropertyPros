import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { EmptyStateComponent } from '../../shared/components/ui.components';
import { SeoService } from '../../core/services/ui.services';

@Component({
  selector: 'app-not-found',
  imports: [RouterLink, EmptyStateComponent],
  template: `
    <div class="container" style="padding:64px 0">
      <div class="card">
        <app-empty-state icon="compass" title="Page not found" message="The page you are looking for doesn't exist or has moved.">
          <a routerLink="/" class="btn btn--primary btn--sm">Go to Home</a>
          <a routerLink="/properties" class="btn btn--outline btn--sm">Browse Properties</a>
        </app-empty-state>
      </div>
    </div>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class NotFoundComponent {
  constructor() { inject(SeoService).set({ title: 'Page not found', noIndex: true }); }
}
