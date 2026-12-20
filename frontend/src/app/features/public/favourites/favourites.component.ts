import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { IconComponent } from '../../../shared/components/icon.component';
import { PropertyCardComponent } from '../../../shared/components/property-card.component';
import { EmptyStateComponent, LoadingStateComponent } from '../../../shared/components/ui.components';
import { PublicApi } from '../../../core/services/data.services';
import { FavouritesService, SeoService } from '../../../core/services/ui.services';
import { PropertyCard } from '../../../core/models/models';

@Component({
  selector: 'app-favourites',
  imports: [RouterLink, IconComponent, PropertyCardComponent, EmptyStateComponent, LoadingStateComponent],
  template: `
    <section class="page-hero">
      <div class="container">
        <nav class="crumbs"><a routerLink="/">Home</a><app-icon name="chevron-right" [size]="12" /><span>Saved Properties</span></nav>
        <h1>Saved Properties</h1>
        <p>Properties you've saved — kept with your account when you're signed in, otherwise on this device. Tap the heart on any listing to add or remove it.</p>
      </div>
    </section>
    <div class="container sec">
      @if (items(); as list) {
        @if (list.length) {
          <div class="fav-grid">@for (p of list; track p.id) { <app-property-card [property]="p" /> }</div>
        } @else {
          <div class="card"><app-empty-state icon="heart" title="No saved properties yet" message="Tap the heart icon on any property to save it here for later.">
            <a routerLink="/properties" class="btn btn--primary btn--sm">Browse Properties</a></app-empty-state></div>
        }
      } @else {
        <app-loading-state variant="cards" [count]="3" />
      }
    </div>`,
  styleUrl: '../info/info-pages.scss',
  styles: [`.fav-grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(270px,1fr));gap:20px}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class FavouritesComponent {
  private readonly api = inject(PublicApi);
  private readonly favs = inject(FavouritesService);
  readonly items = toSignal(
    toObservable(this.favs.ids).pipe(
      switchMap(ids => ids.length === 0 ? of([] as PropertyCard[]) :
        this.api.search({ ids, pageSize: 50 }).pipe(map(r => r.items), catchError(() => of([] as PropertyCard[])), startWith(null)))
    ), { initialValue: null as PropertyCard[] | null }
  );
  constructor() { inject(SeoService).set({ title: 'Saved Properties', url: '/favourites', noIndex: true }); }
}
