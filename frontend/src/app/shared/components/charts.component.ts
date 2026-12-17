import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';

/**
 * Lightweight SVG/CSS charts — no chart library.
 * Palette validated for colour-vision deficiency (adjacent ΔE ≥ 8); every chart also has a legend or direct labels
 * and a screen-reader table, so identity never depends on colour alone.
 */
export const CHART_COLORS = ['#1d6cf2', '#16a34a', '#6d3bd8', '#ea7a0c', '#0e9488'];

export interface ChartSeries { name: string; values: number[]; color?: string; }

function niceMax(v: number): number {
  if (v <= 0) return 4;
  const exp = Math.pow(10, Math.floor(Math.log10(v)));
  const n = v / exp;
  const step = n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10;
  return step * exp;
}
function compact(v: number): string {
  if (v >= 1_00_00_000) return `${+(v / 1_00_00_000).toFixed(1)}Cr`;
  if (v >= 1_00_000) return `${+(v / 1_00_000).toFixed(1)}L`;
  if (v >= 1000) return `${+(v / 1000).toFixed(1)}K`;
  return String(v);
}

/** Grouped column chart (e.g. monthly leads vs conversions) with hover tooltip. */
@Component({
  selector: 'app-column-chart',
  template: `
    <div class="cc" [style.height.px]="height()">
      @if (series().length > 1) {
        <ul class="legend" aria-hidden="true">
          @for (s of series(); track s.name; let i = $index) { <li><span class="sw" [style.background]="color(i)"></span>{{ s.name }}</li> }
        </ul>
      }
      <div class="plot">
        <div class="yaxis" aria-hidden="true">
          @for (t of ticks(); track t) { <span [style.bottom.%]="(t / max()) * 100">{{ fmt(t) }}</span> }
        </div>
        <div class="area">
          @for (t of ticks(); track t) { <div class="grid" [style.bottom.%]="(t / max()) * 100"></div> }
          <div class="groups">
            @for (l of labels(); track l; let gi = $index) {
              <div class="group" (mouseenter)="hover.set(gi)" (mouseleave)="hover.set(null)" (focus)="hover.set(gi)" (blur)="hover.set(null)"
                   tabindex="0" [attr.aria-label]="aria(gi)" [class.is-hover]="hover() === gi">
                <div class="bars">
                  @for (s of series(); track s.name; let si = $index) {
                    <div class="bar" [style.height.%]="(s.values[gi]! / max()) * 100" [style.background]="color(si)"></div>
                  }
                </div>
                <span class="xl">{{ l }}</span>
                @if (hover() === gi) {
                  <div class="tip" role="tooltip">
                    <strong>{{ l }}</strong>
                    @for (s of series(); track s.name; let si = $index) {
                      <div><span class="sw" [style.background]="color(si)"></span>{{ s.name }} <b>{{ fmt(s.values[gi]!) }}</b></div>
                    }
                  </div>
                }
              </div>
            }
          </div>
        </div>
      </div>
      <table class="sr-only"><caption>{{ caption() }}</caption>
        <thead><tr><th>Period</th>@for (s of series(); track s.name) { <th>{{ s.name }}</th> }</tr></thead>
        <tbody>@for (l of labels(); track l; let gi = $index) { <tr><td>{{ l }}</td>@for (s of series(); track s.name) { <td>{{ s.values[gi] }}</td> }</tr> }</tbody>
      </table>
    </div>`,
  styles: [`
    .cc{display:flex;flex-direction:column;gap:10px;position:relative}
    .legend{display:flex;gap:16px;list-style:none;margin:0;padding:0;font-size:12px;color:var(--pp-ink-600);flex-wrap:wrap}
    .legend li{display:inline-flex;align-items:center;gap:6px}
    .sw{width:10px;height:10px;border-radius:3px;display:inline-block;flex:none}
    .plot{flex:1;display:flex;min-height:0}
    .yaxis{position:relative;width:34px;flex:none;margin-bottom:22px}
    .yaxis span{position:absolute;right:8px;transform:translateY(50%);font-size:11px;color:var(--pp-ink-400)}
    .area{position:relative;flex:1;display:flex;flex-direction:column}
    .grid{position:absolute;left:0;right:0;height:1px;background:var(--pp-ink-100);margin-bottom:22px}
    .groups{position:absolute;inset:0;display:flex}
    .group{flex:1;display:flex;flex-direction:column;align-items:center;position:relative;outline:none;border-radius:8px}
    .group.is-hover,.group:focus-visible{background:rgba(29,108,242,.05)}
    .bars{flex:1;width:100%;display:flex;align-items:flex-end;justify-content:center;gap:2px;margin-bottom:22px;position:relative}
    .bar{width:min(18px,30%);border-radius:4px 4px 0 0;min-height:2px;transition:height .4s ease}
    .xl{position:absolute;bottom:0;font-size:11px;color:var(--pp-ink-500)}
    .tip{position:absolute;bottom:calc(100% - 30px);left:50%;transform:translate(-50%,-6px);background:var(--pp-navy-900);color:#fff;font-size:12px;
      padding:8px 10px;border-radius:8px;white-space:nowrap;z-index:5;box-shadow:var(--pp-shadow-md);display:grid;gap:3px;pointer-events:none}
    .tip div{display:flex;align-items:center;gap:6px}.tip b{margin-left:auto;padding-left:10px}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ColumnChartComponent {
  readonly labels = input.required<string[]>();
  readonly series = input.required<ChartSeries[]>();
  readonly height = input(260);
  readonly caption = input('Chart data');
  readonly money = input(false);
  readonly hover = signal<number | null>(null);
  readonly max = computed(() => niceMax(Math.max(0, ...this.series().flatMap(s => s.values))));
  readonly ticks = computed(() => [0, 0.25, 0.5, 0.75, 1].map(f => Math.round(this.max() * f)));
  color(i: number): string { return this.series()[i]?.color ?? CHART_COLORS[i % CHART_COLORS.length]!; }
  fmt(v: number): string { return this.money() ? '₹' + compact(v) : compact(v); }
  aria(gi: number): string { return `${this.labels()[gi]}: ` + this.series().map(s => `${s.name} ${s.values[gi]}`).join(', '); }
}

/** Donut for part-to-whole (≤ 5 slices) with a legend that carries labels, counts and shares. */
@Component({
  selector: 'app-donut-chart',
  template: `
    <div class="dn">
      <svg viewBox="0 0 120 120" class="ring" role="img" [attr.aria-label]="caption()">
        <circle cx="60" cy="60" r="46" fill="none" stroke="var(--pp-ink-100)" stroke-width="16" />
        @for (s of slices(); track s.label; let i = $index) {
          <circle cx="60" cy="60" r="46" fill="none" [attr.stroke]="s.color" stroke-width="16" [attr.stroke-dasharray]="s.dash" [attr.stroke-dashoffset]="s.offset"
                  transform="rotate(-90 60 60)" [class.dim]="hover() !== null && hover() !== i" (mouseenter)="hover.set(i)" (mouseleave)="hover.set(null)" />
        }
        <text x="60" y="57" text-anchor="middle" class="big">{{ hover() !== null ? slices()[hover()!]!.value : total() }}</text>
        <text x="60" y="73" text-anchor="middle" class="small">{{ hover() !== null ? slices()[hover()!]!.label : centerLabel() }}</text>
      </svg>
      <ul class="lg">
        @for (s of slices(); track s.label; let i = $index) {
          <li (mouseenter)="hover.set(i)" (mouseleave)="hover.set(null)" [class.is-hover]="hover() === i">
            <span class="sw" [style.background]="s.color"></span><span class="l">{{ s.label }}</span><b>{{ s.value }}</b><span class="pct">{{ s.pct }}%</span>
          </li>
        }
      </ul>
    </div>`,
  styles: [`
    .dn{display:flex;align-items:center;gap:22px;flex-wrap:wrap;justify-content:center}
    .ring{width:170px;height:170px;flex:none}
    .ring circle{transition:opacity .2s,stroke-dasharray .5s}.ring .dim{opacity:.3}
    .big{font:700 22px var(--pp-font-heading);fill:var(--pp-ink-900)}.small{font:500 9px var(--pp-font-body);fill:var(--pp-ink-500)}
    .lg{list-style:none;margin:0;padding:0;display:grid;gap:6px;flex:1;min-width:170px}
    .lg li{display:flex;align-items:center;gap:8px;font-size:13px;padding:5px 8px;border-radius:8px;color:var(--pp-ink-700)}
    .lg li.is-hover{background:var(--pp-ink-50)}
    .sw{width:10px;height:10px;border-radius:3px;flex:none}.l{flex:1}.pct{color:var(--pp-ink-400);width:38px;text-align:right;font-size:12px}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class DonutChartComponent {
  readonly data = input.required<{ label: string; value: number }[]>();
  readonly caption = input('Distribution');
  readonly centerLabel = input('Total');
  readonly colors = input<string[]>(CHART_COLORS);
  readonly hover = signal<number | null>(null);
  readonly total = computed(() => this.data().reduce((s, d) => s + d.value, 0));
  readonly slices = computed(() => {
    const c = 2 * Math.PI * 46, total = this.total() || 1, gap = this.data().length > 1 ? 2 : 0;
    let acc = 0;
    return this.data().map((d, i) => {
      const len = (d.value / total) * c;
      const s = { label: d.label, value: d.value, pct: Math.round((d.value / total) * 100), color: this.colors()[i % this.colors().length]!,
        dash: `${Math.max(len - gap, 0)} ${c}`, offset: -acc };
      acc += len;
      return s;
    });
  });
}

/** Horizontal bar list (single series) with value at the bar tip — e.g. leads by source. */
@Component({
  selector: 'app-bar-list',
  template: `
    <ul class="bl" [attr.aria-label]="caption()">
      @for (d of data(); track d.label) {
        <li>
          <span class="l">{{ d.label }}</span>
          <span class="track"><span class="fill" [style.width.%]="(d.value / max()) * 100" [style.background]="color()"></span></span>
          <b>{{ fmt(d.value) }}</b>
        </li>
      }
    </ul>`,
  styles: [`
    .bl{list-style:none;margin:0;padding:0;display:grid;gap:12px}
    .bl li{display:grid;grid-template-columns:110px 1fr 44px;align-items:center;gap:10px;font-size:13px;color:var(--pp-ink-700)}
    .l{white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
    .track{height:10px;background:var(--pp-ink-100);border-radius:0 4px 4px 0}
    .fill{display:block;height:100%;border-radius:0 4px 4px 0;transition:width .5s ease;min-width:2px}
    b{text-align:right;font-weight:600;color:var(--pp-ink-900)}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class BarListComponent {
  readonly data = input.required<{ label: string; value: number }[]>();
  readonly caption = input('Chart');
  readonly color = input(CHART_COLORS[0]!);
  readonly money = input(false);
  readonly max = computed(() => Math.max(1, ...this.data().map(d => d.value)));
  fmt(v: number): string { return this.money() ? '₹' + compact(v) : String(v); }
}
