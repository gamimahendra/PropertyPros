import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { SettingsService } from '../../core/services/settings.service';

/** Logo + company name from Settings (falls back to the built-in PropertyPro mark). */
@Component({
  selector: 'app-brand',
  template: `<img [src]="settings.logo()" alt="" [width]="size()" [height]="size()" class="brand-logo" />
    @if (!hideName()) {
      @if (split(); as s) { <span [class]="textClass()">{{ s[0] }}<b>{{ s[1] }}</b></span> } @else { <span [class]="textClass()">{{ settings.company().name }}</span> }
    }`,
  // Parent layouts theme the wordmark through CSS variables (they inherit through the DOM, unlike scoped styles).
  styles: [`:host{display:contents}.brand-logo{object-fit:contain;border-radius:6px;flex:none}
    span{display:var(--brand-text-display,inline);white-space:nowrap;overflow:hidden;text-overflow:ellipsis;max-width:var(--brand-text-max,220px)}
    b{color:var(--brand-accent,var(--pp-blue-600));font-weight:800}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class BrandComponent {
  readonly settings = inject(SettingsService);
  readonly size = input(34);
  readonly hideName = input(false);
  readonly textClass = input('');
  /** "PropertyPro" keeps its two-tone wordmark; any other name is shown as typed. */
  readonly split = computed(() => (this.settings.company().name === 'PropertyPro' ? ['Property', 'Pro'] : null));
}
