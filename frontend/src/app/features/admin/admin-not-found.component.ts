import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { IconComponent } from '../../shared/components/icon.component';
import { SeoService } from '../../core/services/ui.services';

/** Shown for unknown /admin/... addresses (inside the admin layout, so the sidebar stays usable). */
@Component({
  selector: 'app-admin-not-found',
  imports: [RouterLink, IconComponent],
  template: `
    <div class="admin-page">
      <div class="panel" style="text-align:center;padding:48px 20px">
        <span class="nf-ic"><app-icon name="question" [size]="30" /></span>
        <h1 style="margin:14px 0 6px;font-size:var(--pp-text-2xl)">Page not found</h1>
        <p class="muted" style="margin:0 auto 18px;max-width:440px">There is no admin page at <code>{{ url }}</code>. It may have been moved, or the record was deleted.</p>
        <div class="row" style="justify-content:center;gap:10px;flex-wrap:wrap">
          <a routerLink="/admin/dashboard" class="btn btn--primary"><app-icon name="dashboard" [size]="16" /> Go to Dashboard</a>
          <button type="button" class="btn btn--outline" (click)="back()"><app-icon name="arrow-left" [size]="16" /> Go back</button>
        </div>
      </div>
    </div>`,
  styles: [`.nf-ic{width:64px;height:64px;border-radius:50%;display:inline-grid;place-items:center;background:var(--pp-blue-50);color:var(--pp-blue-600)}code{background:var(--pp-ink-50);padding:2px 6px;border-radius:6px;word-break:break-all}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AdminNotFoundComponent {
  private readonly router = inject(Router);
  readonly url = this.router.url;
  constructor() { inject(SeoService).set({ title: 'Page not found', noIndex: true }); }
  back(): void { history.length > 1 ? history.back() : this.router.navigateByUrl('/admin/dashboard'); }
}
