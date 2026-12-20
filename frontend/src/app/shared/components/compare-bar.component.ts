import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { filter, map } from 'rxjs';
import { IconComponent } from './icon.component';
import { ImgFallbackDirective } from './property-card.component';
import { CompareService } from '../../core/services/ui.services';
import { imageUrl } from '../../core/utils/format';

/** Floating comparison tray shown while the visitor has properties selected for comparison. */
@Component({
  selector: 'app-compare-bar',
  imports: [IconComponent, ImgFallbackDirective],
  template: `
    @if (compare.count() > 0 && !onComparePage()) {
      <div class="cb" role="region" aria-label="Compare properties">
        <div class="cb__items">
          @for (p of compare.items(); track p.id) {
            <div class="cb__item">
              <img [src]="img(p.coverImageUrl)" alt="" appImgFallback />
              <span class="truncate">{{ p.title }}</span>
              <button type="button" (click)="compare.remove(p.id)" [attr.aria-label]="'Remove ' + p.title"><app-icon name="x" [size]="14" /></button>
            </div>
          }
          @for (s of slots(); track s) { <div class="cb__slot"><app-icon name="plus" [size]="14" /> Add property</div> }
        </div>
        <div class="cb__actions">
          <button type="button" class="btn btn--ghost btn--sm" (click)="compare.clear()">Clear</button>
          <button type="button" class="btn btn--accent btn--sm" [disabled]="compare.count() < 2" (click)="go()">
            <app-icon name="compare" [size]="15" /> Compare ({{ compare.count() }})
          </button>
        </div>
      </div>
    }`,
  styles: [`
    .cb{position:fixed;left:50%;transform:translateX(-50%);bottom:18px;z-index:900;display:flex;gap:16px;align-items:center;background:#fff;
        border:1px solid var(--pp-border);box-shadow:var(--pp-shadow-lg);border-radius:16px;padding:10px 12px;max-width:calc(100vw - 24px);width:860px}
    .cb__items{display:flex;gap:8px;flex:1;min-width:0}
    .cb__item,.cb__slot{flex:1;min-width:0;display:flex;align-items:center;gap:8px;border:1px solid var(--pp-border);border-radius:10px;padding:6px;font-size:12px;font-weight:600}
    .cb__item img{width:40px;height:32px;border-radius:6px;object-fit:cover;flex:none}
    .cb__item button{border:0;background:var(--pp-ink-100);border-radius:50%;width:22px;height:22px;display:grid;place-items:center;cursor:pointer;flex:none;margin-left:auto}
    .cb__slot{border-style:dashed;color:var(--pp-ink-400);justify-content:center}
    .cb__actions{display:flex;gap:6px;flex:none}
    @media (max-width:720px){.cb{bottom:76px;flex-direction:column;align-items:stretch;gap:8px}.cb__slot{display:none}.cb__actions .btn{flex:1}}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class CompareBarComponent {
  readonly compare = inject(CompareService);
  private readonly router = inject(Router);
  readonly slots = computed(() => Array.from({ length: CompareService.MAX - this.compare.count() }, (_, i) => i));
  private readonly url = toSignal(this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(e => (e as NavigationEnd).urlAfterRedirects)), { initialValue: this.router.url });
  readonly onComparePage = computed(() => this.url().startsWith('/compare'));
  img(u: string | null): string { return imageUrl(u, 120); }
  go(): void { this.router.navigate(['/compare'], { queryParams: { ids: this.compare.items().map(i => i.id).join(',') } }); }
}
