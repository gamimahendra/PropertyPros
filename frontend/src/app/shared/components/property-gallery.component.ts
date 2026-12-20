import { ChangeDetectionStrategy, Component, HostListener, computed, input, output, signal } from '@angular/core';
import { IconComponent } from './icon.component';
import { ImgFallbackDirective } from './property-card.component';
import { Media } from '../../core/models/models';
import { imageUrl } from '../../core/utils/format';

/** Large image + thumbnails, keyboard & swipe navigation, full-screen lightbox and video-tour trigger. */
@Component({
  selector: 'app-property-gallery',
  imports: [IconComponent, ImgFallbackDirective],
  template: `
    <div class="gal">
      <div class="gal__stage" (touchstart)="touchStart($event)" (touchend)="touchEnd($event)">
        @if (current(); as img) {
          <img class="gal__main" [src]="url(img.url, 1400)" [alt]="(img.caption || title()) + ' — photo ' + (index() + 1)" appImgFallback (click)="lightbox.set(true)" />
        } @else {
          <img class="gal__main" src="assets/img/property-placeholder.svg" [alt]="title()" />
        }
        <ng-content select="[galleryOverlay]" />
        @if (images().length > 1) {
          <button type="button" class="gal__nav gal__nav--prev" (click)="prev()" aria-label="Previous photo"><app-icon name="chevron-left" [size]="20" /></button>
          <button type="button" class="gal__nav gal__nav--next" (click)="next()" aria-label="Next photo"><app-icon name="chevron-right" [size]="20" /></button>
          <span class="gal__counter">{{ index() + 1 }} / {{ images().length }}</span>
        }
        @if (hasVideo()) {
          <button type="button" class="gal__video" (click)="videoClick.emit()"><app-icon name="play-circle" [size]="18" /> Video Tour</button>
        }
        <button type="button" class="gal__expand" (click)="lightbox.set(true)" aria-label="View full screen"><app-icon name="area" [size]="16" /></button>
      </div>
      @if (images().length > 1) {
        <div class="gal__thumbs" role="tablist">
          @for (img of visibleThumbs(); track img.id; let i = $index) {
            <button type="button" class="gal__thumb" [class.is-active]="i === index()" (click)="index.set(i)" role="tab" [attr.aria-selected]="i === index()">
              <img [src]="url(img.url, 240)" [alt]="img.caption || 'Thumbnail'" loading="lazy" appImgFallback />
              @if ($last && extra() > 0) { <span class="gal__more">+{{ extra() }}<small>Photos</small></span> }
            </button>
          }
        </div>
      }
    </div>

    @if (lightbox()) {
      <div class="lb" role="dialog" aria-modal="true" aria-label="Photo viewer" (click)="lightbox.set(false)">
        <button type="button" class="lb__close" aria-label="Close" (click)="lightbox.set(false)"><app-icon name="x" [size]="22" /></button>
        @if (current(); as img) {
          <img [src]="url(img.url, 2000)" [alt]="img.caption || title()" (click)="$event.stopPropagation()" appImgFallback />
          <div class="lb__caption">{{ img.caption }} · {{ index() + 1 }} / {{ images().length }}</div>
        }
        <button type="button" class="lb__nav lb__nav--prev" (click)="$event.stopPropagation(); prev()" aria-label="Previous"><app-icon name="chevron-left" [size]="26" /></button>
        <button type="button" class="lb__nav lb__nav--next" (click)="$event.stopPropagation(); next()" aria-label="Next"><app-icon name="chevron-right" [size]="26" /></button>
      </div>
    }`,
  styleUrl: './property-gallery.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PropertyGalleryComponent {
  readonly images = input<Media[]>([]);
  readonly title = input('');
  readonly hasVideo = input(false);
  readonly videoClick = output<void>();

  readonly index = signal(0);
  readonly lightbox = signal(false);
  private touchX = 0;

  readonly current = computed(() => this.images()[this.index()] ?? null);
  readonly visibleThumbs = computed(() => this.images().slice(0, 5));
  readonly extra = computed(() => Math.max(0, this.images().length - 5));

  url(u: string, w: number): string { return imageUrl(u, w); }

  next(): void { const n = this.images().length; if (n) this.index.set((this.index() + 1) % n); }
  prev(): void { const n = this.images().length; if (n) this.index.set((this.index() - 1 + n) % n); }

  touchStart(e: TouchEvent): void { this.touchX = e.changedTouches[0]?.clientX ?? 0; }
  touchEnd(e: TouchEvent): void {
    const dx = (e.changedTouches[0]?.clientX ?? 0) - this.touchX;
    if (Math.abs(dx) > 40) (dx < 0 ? this.next() : this.prev());
  }

  @HostListener('document:keydown', ['$event'])
  onKey(e: KeyboardEvent): void {
    if (!this.lightbox()) return;
    if (e.key === 'ArrowRight') this.next();
    else if (e.key === 'ArrowLeft') this.prev();
    else if (e.key === 'Escape') this.lightbox.set(false);
  }
}
