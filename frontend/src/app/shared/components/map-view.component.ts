import {
  AfterViewInit, ChangeDetectionStrategy, Component, ElementRef, Injectable, OnDestroy, ViewChild, effect, input, output, signal
} from '@angular/core';
import type * as Leaflet from 'leaflet';
import { environment } from '../../../environments/environment';
import { NearbyPlace, PropertyCard } from '../../core/models/models';
import { COMMERCIAL_TYPES, formatPriceShort } from '../../core/utils/format';

export interface MapBounds { north: number; south: number; east: number; west: number; }

/**
 * Map provider isolation: Leaflet (BSD-2-Clause) + OpenStreetMap tiles — no API key or paid account.
 * OSM's public tile servers are donation-funded and rate-limited (https://operations.osmfoundation.org/policies/tiles/):
 * fine for development and demos; for production traffic point environment.map.tileUrl at your own / a permitted tile server.
 */
@Injectable({ providedIn: 'root' })
export class MapService {
  private lib?: Promise<typeof Leaflet>;
  load(): Promise<typeof Leaflet> {
    return (this.lib ??= import('leaflet').then(m => ((m as unknown as { default?: typeof Leaflet }).default ?? m) as typeof Leaflet));
  }
  tileUrl(): string { return environment.map.tileUrl; }
  attribution(): string { return environment.map.attribution; }
}

const POI_GLYPH: Record<string, string> = { School: 'S', Hospital: 'H', Metro: 'M', Mall: '🛍' };

@Component({
  selector: 'app-map-view',
  template: `
    <div #host class="mv" [style.height]="height()"></div>
    @if (failed()) {
      <div class="mv__fallback">
        <strong>Map unavailable</strong>
        <span>The map tiles could not be loaded. Listings are still shown on the left.</span>
      </div>
    }
    @if (offline() && !failed()) { <div class="mv__note">Map tiles unavailable offline — markers are still accurate.</div> }`,
  styles: [`
    .mv__note{position:absolute;left:10px;bottom:10px;z-index:500;background:rgba(255,255,255,.92);border:1px solid var(--pp-border);border-radius:8px;padding:6px 10px;font-size:12px;color:var(--pp-ink-600)}
    :host{display:block;position:relative}
    .mv{width:100%;border-radius:inherit;z-index:0}
    .mv__fallback{position:absolute;inset:0;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:6px;background:var(--pp-ink-50);color:var(--pp-ink-600);text-align:center;padding:20px;border-radius:inherit}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class MapViewComponent implements AfterViewInit, OnDestroy {
  @ViewChild('host', { static: true }) host!: ElementRef<HTMLDivElement>;

  readonly properties = input<PropertyCard[]>([]);
  readonly pois = input<NearbyPlace[]>([]);
  readonly selectedId = input<number | null>(null);
  readonly center = input<[number, number] | null>(null);
  readonly zoom = input(environment.map.defaultZoom);
  readonly height = input('100%');
  /** Single-property mode: shows a home pin instead of price markers. */
  readonly homeMarker = input<[number, number] | null>(null);
  readonly fitToMarkers = input(true);
  readonly interactive = input(true);

  readonly markerClick = output<number>();
  readonly boundsChange = output<MapBounds>();
  readonly mapClick = output<[number, number]>();

  readonly failed = signal(false);
  /** Tiles unreachable (offline / blocked): markers still work on a plain background. */
  readonly offline = signal(false);

  private L?: typeof Leaflet;
  private map?: Leaflet.Map;
  private markerLayer?: Leaflet.LayerGroup;
  private tiles?: Leaflet.TileLayer;
  private home?: Leaflet.Marker;
  private poiLayer?: Leaflet.LayerGroup;
  private markers = new Map<number, Leaflet.Marker>();
  private fitted = false;
  private suppressBounds = false;

  constructor(private readonly maps: MapService) {
    effect(() => { const props = this.properties(); if (this.map) this.renderProperties(props); });
    effect(() => { const pois = this.pois(); if (this.map) this.renderPois(pois); });
    effect(() => { const id = this.selectedId(); if (this.map) this.highlight(id); });
    effect(() => { const c = this.center(); if (this.map && c) this.map.setView(c, this.map.getZoom()); });
    effect(() => {
      const h = this.homeMarker();
      if (!this.map || !this.L || !h) return;
      if (this.home) this.home.setLatLng(h);
      else this.home = this.L.marker(h, { icon: this.L.divIcon({ className: '', html: '<div class="pp-home-marker"></div>', iconSize: [0, 0] }) }).addTo(this.map);
      this.map.panTo(h);
    });
  }

  async ngAfterViewInit(): Promise<void> {
    try {
      this.L = await this.maps.load();
      const L = this.L;
      const start = this.homeMarker() ?? this.center() ?? environment.map.defaultCenter;
      this.map = L.map(this.host.nativeElement, {
        center: start, zoom: this.zoom(), zoomControl: true, scrollWheelZoom: this.interactive(), dragging: this.interactive(), attributionControl: true
      });
      this.tiles = L.tileLayer(this.maps.tileUrl(), { attribution: this.maps.attribution(), maxZoom: 19 });
      let tileErrors = 0;
      this.tiles.on('tileerror', () => { if (++tileErrors === 6) this.offline.set(true); });
      this.tiles.on('tileload', () => this.offline.set(false));
      this.tiles.addTo(this.map);
      this.markerLayer = L.layerGroup().addTo(this.map);
      this.poiLayer = L.layerGroup().addTo(this.map);
      const home = this.homeMarker();
      if (home) {
        this.home = L.marker(home, { icon: L.divIcon({ className: '', html: '<div class="pp-home-marker"></div>', iconSize: [0, 0] }), keyboard: false }).addTo(this.map);
      }
      this.map.on('click', (e: Leaflet.LeafletMouseEvent) => this.mapClick.emit([+e.latlng.lat.toFixed(6), +e.latlng.lng.toFixed(6)]));
      this.map.on('moveend', () => {
        if (this.suppressBounds || !this.map) return;
        const b = this.map.getBounds();
        this.boundsChange.emit({ north: b.getNorth(), south: b.getSouth(), east: b.getEast(), west: b.getWest() });
      });
      this.renderProperties(this.properties());
      this.renderPois(this.pois());
      setTimeout(() => this.map?.invalidateSize(), 50);
    } catch {
      this.failed.set(true);
    }
  }

  /** Re-centres on the current markers (used by "Search this area" resets). */
  fit(): void {
    if (!this.map || !this.L || this.markers.size === 0) return;
    const group = this.L.featureGroup([...this.markers.values()]);
    this.suppressBounds = true;
    this.map.fitBounds(group.getBounds().pad(0.15), { maxZoom: 14 });
    setTimeout(() => (this.suppressBounds = false), 400);
  }

  invalidate(): void { setTimeout(() => this.map?.invalidateSize(), 30); }

  zoomBy(delta: number): void { if (this.map) this.map.setZoom(this.map.getZoom() + delta); }

  currentCenter(): [number, number] | null {
    const c = this.map?.getCenter();
    return c ? [c.lat, c.lng] : null;
  }

  private renderProperties(props: PropertyCard[]): void {
    if (!this.L || !this.markerLayer) return;
    const L = this.L;
    this.markerLayer.clearLayers();
    this.markers.clear();
    for (const p of props) {
      const cls = COMMERCIAL_TYPES.includes(p.propertyType) ? 'is-commercial' : p.purpose === 'Rent' ? 'is-rent' : '';
      const icon = L.divIcon({ className: '', html: `<div class="pp-price-marker ${cls}">${formatPriceShort(p.price)}</div>`, iconSize: [0, 0] });
      const m = L.marker([p.latitude, p.longitude], { icon, title: p.title, riseOnHover: true }).on('click', () => this.markerClick.emit(p.id));
      m.addTo(this.markerLayer);
      this.markers.set(p.id, m);
    }
    this.highlight(this.selectedId());
    if (this.fitToMarkers() && !this.fitted && props.length) {
      this.fitted = true;
      this.fit();
    }
  }

  private renderPois(pois: NearbyPlace[]): void {
    if (!this.L || !this.poiLayer) return;
    const L = this.L;
    this.poiLayer.clearLayers();
    for (const n of pois) {
      const icon = L.divIcon({ className: '', html: `<div class="pp-poi-marker ${n.category}" title="${n.name}">${POI_GLYPH[n.category] ?? '•'}</div>`, iconSize: [0, 0] });
      L.marker([n.latitude, n.longitude], { icon, title: n.name }).bindTooltip(`${n.name} · ${n.distanceKm} km`).addTo(this.poiLayer);
    }
  }

  private highlight(id: number | null): void {
    this.markers.forEach((m, key) => {
      const el = m.getElement()?.querySelector('.pp-price-marker');
      el?.classList.toggle('is-active', key === id);
      if (key === id) m.setZIndexOffset(1000); else m.setZIndexOffset(0);
    });
  }

  ngOnDestroy(): void {
    this.map?.remove();
  }
}
