import { ChangeDetectionStrategy, Component, computed, effect, input, output, signal } from '@angular/core';
import { IconComponent } from './icon.component';
import { formatPrice } from '../../core/utils/format';

/** Reusable home-loan EMI calculator (reducing-balance formula). */
@Component({
  selector: 'app-emi-calculator',
  imports: [IconComponent],
  template: `
    <div class="emi" [class.emi--compact]="compact()">
      <div class="emi__head">
        <h3><app-icon name="calculator" [size]="18" /> EMI Calculator</h3>
        @if (!compact()) { <span class="muted text-xs">Indicative only · not a loan offer</span> }
      </div>

      <div class="emi__rows">
        <div class="emi__row">
          <label [for]="uid + '-price'">Property Price <span class="muted">{{ fmt(price()) }}</span></label>
          <div class="input-group"><span class="addon">₹</span>
            <input [id]="uid + '-price'" class="input" type="number" inputmode="numeric" [value]="price()" (input)="setPrice(num($event))" min="100000" step="100000" /></div>
        </div>
        <div class="emi__row">
          <label [for]="uid + '-down'">Down Payment <span class="muted">{{ downPct() }}% · {{ fmt(down()) }}</span></label>
          <div class="input-group"><span class="addon">₹</span>
            <input [id]="uid + '-down'" class="input" type="number" inputmode="numeric" [value]="down()" (input)="setDown(num($event))" min="0" [max]="price()" step="50000" /></div>
        </div>
        <div class="emi__row emi__row--ro">
          <label>Loan Amount</label>
          <strong>{{ fmt(loan()) }}</strong>
        </div>
        <div class="emi__row">
          <label [for]="uid + '-rate'">Interest Rate <strong>{{ rate() }}%</strong></label>
          <input [id]="uid + '-rate'" class="range" type="range" min="6" max="15" step="0.05" [value]="rate()" (input)="rate.set(round(num($event)))" [style.--pct]="((rate() - 6) / 9) * 100 + '%'" />
        </div>
        <div class="emi__row">
          <label [for]="uid + '-tenure'">Tenure <strong>{{ tenure() }} Years</strong></label>
          <input [id]="uid + '-tenure'" class="range" type="range" min="1" max="30" step="1" [value]="tenure()" (input)="tenure.set(num($event))" [style.--pct]="((tenure() - 1) / 29) * 100 + '%'" />
        </div>
      </div>

      <div class="emi__result">
        <div class="emi__donut" [style.background]="donut()" aria-hidden="true"><span></span></div>
        <div class="emi__figures">
          <div class="emi__label">Estimated EMI</div>
          <div class="emi__value">{{ fmtFull(emi()) }} <small>/ month</small></div>
          <dl>
            <div><dt><span class="sw sw--p"></span>Principal</dt><dd>{{ fmt(loan()) }}</dd></div>
            <div><dt><span class="sw sw--i"></span>Total Interest</dt><dd>{{ fmt(totalInterest()) }}</dd></div>
            <div><dt>Total Payment</dt><dd>{{ fmt(totalPayment()) }}</dd></div>
          </dl>
        </div>
      </div>
      @if (showAgentCta()) {
        <button type="button" class="btn btn--accent btn--block" (click)="talkToAgent.emit()"><app-icon name="phone" [size]="16" /> Talk to an Agent</button>
      }
    </div>`,
  styles: [`
    .emi{display:flex;flex-direction:column;gap:14px}
    .emi__head{display:flex;justify-content:space-between;align-items:center}
    .emi__head h3{font-size:var(--pp-text-md);display:flex;gap:8px;align-items:center}
    .emi__rows{display:flex;flex-direction:column;gap:12px}
    .emi__row label{display:flex;justify-content:space-between;font-size:var(--pp-text-xs);font-weight:600;color:var(--pp-ink-600);margin-bottom:6px}
    .emi__row--ro{display:flex;justify-content:space-between;align-items:center;background:var(--pp-ink-50);border-radius:8px;padding:10px 12px}
    .emi__row--ro label{margin:0}
    .emi__result{display:flex;gap:16px;align-items:center;background:var(--pp-blue-50);border-radius:var(--pp-radius-md);padding:16px}
    .emi__donut{width:92px;height:92px;border-radius:50%;flex:none;display:grid;place-items:center}
    .emi__donut span{width:58px;height:58px;border-radius:50%;background:var(--pp-blue-50)}
    .emi__label{font-size:var(--pp-text-xs);color:var(--pp-ink-600);font-weight:600}
    .emi__value{font:800 1.5rem/1.2 var(--pp-font-heading);color:var(--pp-blue-700)}
    .emi__value small{font-size:12px;font-weight:600;color:var(--pp-ink-500)}
    dl{margin:8px 0 0;display:grid;gap:4px;font-size:12px}
    dl div{display:flex;justify-content:space-between;gap:12px}
    dt{color:var(--pp-ink-500);display:flex;align-items:center;gap:6px}dd{margin:0;font-weight:700;color:var(--pp-ink-900)}
    .sw{width:8px;height:8px;border-radius:2px}.sw--p{background:var(--pp-navy-800)}.sw--i{background:var(--pp-blue-500)}
    .emi__figures{flex:1;min-width:0}
    .emi--compact .emi__result{flex-direction:column;align-items:stretch}.emi--compact .emi__donut{display:none}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EmiCalculatorComponent {
  readonly propertyPrice = input<number | null>(5_000_000);
  readonly compact = input(false);
  readonly showAgentCta = input(true);
  readonly talkToAgent = output<void>();

  readonly uid = 'emi-' + Math.random().toString(36).slice(2, 7);
  readonly price = signal(5_000_000);
  readonly down = signal(1_000_000);
  readonly rate = signal(8.5);
  readonly tenure = signal(20);

  constructor() {
    effect(() => {
      const p = this.propertyPrice();
      if (p && p > 0) {
        this.price.set(p);
        this.down.set(Math.round(p * 0.2));
      }
    });
  }

  readonly loan = computed(() => Math.max(0, this.price() - this.down()));
  readonly downPct = computed(() => (this.price() ? Math.round((this.down() / this.price()) * 100) : 0));
  readonly emi = computed(() => {
    const p = this.loan(), r = this.rate() / 12 / 100, n = this.tenure() * 12;
    if (!p || !n) return 0;
    if (r === 0) return p / n;
    const f = Math.pow(1 + r, n);
    return (p * r * f) / (f - 1);
  });
  readonly totalPayment = computed(() => this.emi() * this.tenure() * 12);
  readonly totalInterest = computed(() => Math.max(0, this.totalPayment() - this.loan()));
  readonly donut = computed(() => {
    const total = this.totalPayment() || 1;
    const pct = (this.loan() / total) * 100;
    return `conic-gradient(var(--pp-navy-800) 0 ${pct}%, var(--pp-blue-500) ${pct}% 100%)`;
  });

  setPrice(v: number | null): void {
    const p = Math.max(0, v ?? 0);
    this.price.set(p);
    if (this.down() > p) this.down.set(p);
  }
  setDown(v: number | null): void { this.down.set(Math.min(Math.max(0, v ?? 0), this.price())); }
  num(e: Event): number { return Number((e.target as HTMLInputElement).value) || 0; }
  round(v: number): number { return Math.round(v * 100) / 100; }
  fmt(v: number): string { return formatPrice(Math.round(v)); }
  fmtFull(v: number): string { return '₹ ' + Math.round(v).toLocaleString('en-IN'); }
}
