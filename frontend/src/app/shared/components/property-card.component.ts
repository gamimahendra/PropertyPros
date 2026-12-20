import { ChangeDetectionStrategy, Component, Directive, ElementRef, HostListener, computed, inject, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IconComponent } from './icon.component';
import { PropertyCard } from '../../core/models/models';
import {
  PLACEHOLDER_IMAGE, PROPERTY_TYPE_LABELS, formatArea, imageUrl, listingPrice, propertyBadge, telLink, whatsappLink
} from '../../core/utils/format';
import { CompareService, FavouritesService, NotifyService } from '../../core/services/ui.services';
import { EnquiryDialogService } from './enquiry-dialog.service';

/** Swaps a broken image for the branded placeholder illustration. */
@Directive({ selector: 'img[appImgFallback]' })
export class ImgFallbackDirective {
  private readonly el = inject<ElementRef<HTMLImageElement>>(ElementRef);
  @HostListener('error') onError(): void {
    const img = this.el.nativeElement;
    if (!img.src.endsWith(PLACEHOLDER_IMAGE)) img.src = PLACEHOLDER_IMAGE;
  }
}

/**
 * The single property card used everywhere (home, search grid/list, map, favourites, similar, admin).
 * Variants: grid (vertical), list (horizontal), compact (map list / small rails).
 */
@Component({
  selector: 'app-property-card',
  imports: [RouterLink, IconComponent, ImgFallbackDirective],
  templateUrl: './property-card.component.html',
  styleUrl: './property-card.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class]': '"pc pc--" + variant()', '[class.is-selected]': 'selected()' }
})
export class PropertyCardComponent {
  private readonly favourites = inject(FavouritesService);
  private readonly compare = inject(CompareService);
  private readonly notify = inject(NotifyService);
  private readonly dialog = inject(EnquiryDialogService);

  readonly property = input.required<PropertyCard>();
  readonly variant = input<'grid' | 'list' | 'compact'>('grid');
  readonly showActions = input(true);
  readonly selected = input(false);
  /** Admin usage: link to the admin view instead of the public page. */
  readonly link = input<string | unknown[] | null>(null);
  readonly hovered = output<number | null>();

  readonly badge = computed(() => propertyBadge(this.property()));
  readonly price = computed(() => listingPrice(this.property()));
  readonly area = computed(() => formatArea(this.property().areaSqFt));
  readonly typeLabel = computed(() => PROPERTY_TYPE_LABELS[this.property().propertyType]);
  readonly image = computed(() => imageUrl(this.property().coverImageUrl, this.variant() === 'compact' ? 400 : 700));
  readonly detailLink = computed(() => this.link() ?? ['/properties', this.property().id]);
  /** Availability shown on every card: sold / rented / under construction / ready to move. */
  readonly availability = computed(() => {
    const p = this.property();
    if (p.status === 'Sold') return { text: 'Sold', tone: 'red' };
    if (p.status === 'Rented') return { text: 'Rented', tone: 'red' };
    if (p.status === 'UnderOffer') return { text: 'Under Offer', tone: 'orange' };
    if (p.status !== 'Available') return { text: 'Not available', tone: 'gray' };
    return p.possession === 'UnderConstruction' ? { text: 'Under Construction', tone: 'orange' } : { text: p.purpose === 'Rent' ? 'Available Now' : 'Ready to Move', tone: 'green' };
  });
  readonly isFav = computed(() => this.favourites.ids().includes(this.property().id));
  readonly inCompare = computed(() => this.compare.items().some(i => i.id === this.property().id));
  readonly whatsapp = computed(() => {
    const p = this.property();
    return whatsappLink(p.agentWhatsApp ?? p.agentPhone ?? '+91 98765 43210',
      `Hi, I'm interested in "${p.title}" (${p.propertyCode}) in ${p.locality}. Please share more details.`);
  });
  readonly tel = computed(() => telLink(this.property().agentPhone ?? '+91 98765 43210'));

  toggleFavourite(ev: Event): void {
    ev.preventDefault();
    ev.stopPropagation();
    const saved = this.favourites.toggle(this.property().id);
    this.notify.info(saved ? 'Saved to your favourites' : 'Removed from favourites');
  }

  toggleCompare(ev: Event): void {
    ev.preventDefault();
    ev.stopPropagation();
    if (!this.compare.toggle(this.property())) this.notify.warning('You can compare up to 3 properties. Remove one to add another.');
  }

  scheduleVisit(ev: Event): void {
    ev.preventDefault();
    this.dialog.open('visit', this.property());
  }
}
