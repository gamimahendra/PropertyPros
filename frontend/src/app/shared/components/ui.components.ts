import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IconComponent } from './icon.component';
import {
  CUSTOMER_TYPE_LABELS, FOLLOWUP_TYPE_LABELS, LEAD_SOURCE_LABELS, LEAD_STATUS_LABELS, PRIORITY_LABELS, PROPERTY_STATUS_LABELS,
  VISIT_STATUS_LABELS, initials
} from '../../core/utils/format';

type BadgeKind = 'lead' | 'visit' | 'property' | 'followup' | 'priority' | 'customer' | 'source' | 'followupType' | 'role';

const COLOR: Record<BadgeKind, Record<string, string>> = {
  lead: { New: 'blue', Contacted: 'orange', Interested: 'teal', SiteVisit: 'purple', Negotiation: 'red', Converted: 'green', Lost: 'gray' },
  visit: { Scheduled: 'blue', Confirmed: 'teal', Completed: 'green', Cancelled: 'gray', NoShow: 'red' },
  property: { Draft: 'blue', Available: 'green', UnderOffer: 'orange', Sold: 'red', Rented: 'purple', Inactive: 'gray' },
  followup: { Pending: 'orange', Completed: 'green', Cancelled: 'gray' },
  priority: { Low: 'gray', Medium: 'blue', High: 'orange', Hot: 'red' },
  customer: { Buyer: 'blue', Seller: 'purple', Tenant: 'teal', Landlord: 'orange', Investor: 'navy' },
  source: { Website: 'blue', WhatsApp: 'green', Direct: 'navy', Google: 'orange', Facebook: 'blue', Referral: 'purple', PropertyPortal: 'teal', Other: 'gray' },
  followupType: { Call: 'blue', WhatsApp: 'green', Email: 'purple', Meeting: 'orange' },
  role: { Admin: 'navy', Agent: 'blue', Sales: 'teal', Customer: 'gray' },
};
const LABELS: Partial<Record<BadgeKind, Record<string, string>>> = {
  lead: LEAD_STATUS_LABELS, visit: VISIT_STATUS_LABELS, property: PROPERTY_STATUS_LABELS, priority: PRIORITY_LABELS,
  customer: CUSTOMER_TYPE_LABELS, source: LEAD_SOURCE_LABELS, followupType: FOLLOWUP_TYPE_LABELS
};

/** One status badge for every enum in the product (lead status, visit status, priority…). */
@Component({
  selector: 'app-status-badge',
  template: `<span class="badge badge--pill" [class]="'badge--' + color()"><span class="dot"></span>{{ label() }}</span>`,
  styles: [`.dot{width:6px;height:6px}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class StatusBadgeComponent {
  readonly kind = input.required<BadgeKind>();
  readonly value = input.required<string | null | undefined>();
  readonly color = computed(() => COLOR[this.kind()][this.value() ?? ''] ?? 'gray');
  readonly label = computed(() => (this.value() ? LABELS[this.kind()]?.[this.value()!] ?? this.value() : '—'));
}

@Component({
  selector: 'app-page-header',
  imports: [RouterLink, IconComponent],
  template: `
    <div class="ph">
      <div class="ph__text">
        @if (backLink()) {
          <a class="ph__back" [routerLink]="backLink()"><app-icon name="arrow-left" [size]="16" /> {{ backLabel() }}</a>
        }
        <h1>{{ title() }}</h1>
        @if (subtitle()) { <p>{{ subtitle() }}</p> }
      </div>
      <div class="ph__actions"><ng-content /></div>
    </div>`,
  styles: [`
    .ph{display:flex;align-items:flex-end;justify-content:space-between;gap:16px;flex-wrap:wrap;margin-bottom:20px}
    .ph h1{font-size:1.6rem}
    .ph p{margin:4px 0 0;color:var(--pp-ink-500);font-size:var(--pp-text-sm)}
    .ph__back{display:inline-flex;align-items:center;gap:6px;font-size:var(--pp-text-sm);font-weight:600;color:var(--pp-ink-500);margin-bottom:8px}
    .ph__back:hover{color:var(--pp-blue-600)}
    .ph__actions{display:flex;gap:10px;flex-wrap:wrap}
    @media (max-width:640px){.ph h1{font-size:1.35rem}.ph__actions{width:100%}.ph__actions ::ng-deep .btn{flex:1}}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PageHeaderComponent {
  readonly title = input.required<string>();
  readonly subtitle = input<string | null>(null);
  readonly backLink = input<string | unknown[] | null>(null);
  readonly backLabel = input('Back');
}

@Component({
  selector: 'app-empty-state',
  imports: [IconComponent],
  template: `
    <div class="es" [class.es--compact]="compact()">
      <div class="es__icon"><app-icon [name]="icon()" [size]="compact() ? 22 : 30" /></div>
      <h3>{{ title() }}</h3>
      @if (message()) { <p>{{ message() }}</p> }
      <div class="es__actions"><ng-content /></div>
    </div>`,
  styles: [`
    .es{text-align:center;padding:48px 20px;display:flex;flex-direction:column;align-items:center;gap:6px}
    .es__icon{width:68px;height:68px;border-radius:50%;background:var(--pp-blue-50);color:var(--pp-blue-600);display:grid;place-items:center;margin-bottom:8px}
    .es h3{font-size:var(--pp-text-lg)}
    .es p{color:var(--pp-ink-500);max-width:420px;margin:0;font-size:var(--pp-text-sm)}
    .es__actions{margin-top:12px;display:flex;gap:10px;flex-wrap:wrap;justify-content:center}
    .es--compact{padding:24px 12px}.es--compact .es__icon{width:48px;height:48px}.es--compact h3{font-size:var(--pp-text-md)}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EmptyStateComponent {
  readonly icon = input('search');
  readonly title = input('Nothing here yet');
  readonly message = input<string | null>(null);
  readonly compact = input(false);
}

@Component({
  selector: 'app-error-state',
  imports: [IconComponent],
  template: `
    <div class="err">
      <div class="err__icon"><app-icon name="alert" [size]="26" /></div>
      <h3>{{ title() }}</h3>
      <p>{{ message() }}</p>
      <button type="button" class="btn btn--outline btn--sm" (click)="retry.emit()"><app-icon name="refresh" [size]="14" /> Try again</button>
    </div>`,
  styles: [`
    .err{text-align:center;padding:40px 20px;display:flex;flex-direction:column;align-items:center;gap:6px}
    .err__icon{width:60px;height:60px;border-radius:50%;background:var(--pp-red-50);color:var(--pp-red-600);display:grid;place-items:center;margin-bottom:6px}
    .err h3{font-size:var(--pp-text-lg)}.err p{color:var(--pp-ink-500);margin:0 0 10px;font-size:var(--pp-text-sm)}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ErrorStateComponent {
  readonly title = input('Could not load data');
  readonly message = input('Please check your connection and try again.');
  readonly retry = output<void>();
}

/** Skeleton placeholders: cards, rows or a block. */
@Component({
  selector: 'app-loading-state',
  template: `
    @switch (variant()) {
      @case ('cards') {
        <div class="ls-cards">
          @for (i of items(); track i) {
            <div class="ls-card"><div class="skeleton ls-img"></div><div class="skeleton ls-line w70"></div><div class="skeleton ls-line w40"></div><div class="skeleton ls-line w55"></div></div>
          }
        </div>
      }
      @case ('rows') {
        <div class="ls-rows">@for (i of items(); track i) { <div class="ls-row"><div class="skeleton ls-av"></div><div class="flex1"><div class="skeleton ls-line w55"></div><div class="skeleton ls-line w30"></div></div></div> }</div>
      }
      @default { <div class="skeleton" [style.height.px]="height()"></div> }
    }`,
  styles: [`
    .ls-cards{display:grid;grid-template-columns:repeat(auto-fill,minmax(250px,1fr));gap:20px}
    .ls-card{background:#fff;border:1px solid var(--pp-border);border-radius:var(--pp-radius-lg);padding:12px}
    .ls-img{height:170px;border-radius:var(--pp-radius-md);margin-bottom:12px}
    .ls-line{height:12px;margin:8px 0}.w70{width:70%}.w55{width:55%}.w40{width:40%}.w30{width:30%}
    .ls-row{display:flex;gap:12px;align-items:center;padding:10px 0}.ls-av{width:36px;height:36px;border-radius:50%;flex:none}.flex1{flex:1}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class LoadingStateComponent {
  readonly variant = input<'cards' | 'rows' | 'block'>('block');
  readonly count = input(6);
  readonly height = input(200);
  readonly items = computed(() => Array.from({ length: this.count() }, (_, i) => i));
}

@Component({
  selector: 'app-avatar',
  template: `
    <span class="avatar" [class.avatar--sm]="size() === 'sm'" [class.avatar--lg]="size() === 'lg'" [class.avatar--xl]="size() === 'xl'"
          [style.background]="photo() ? null : gradient()" [attr.title]="name()">
      @if (photo()) { <img [src]="photo()" [alt]="name()" loading="lazy" (error)="failed.set(true)" /> } @else { {{ letters() }} }
    </span>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AvatarComponent {
  readonly name = input<string | null>('');
  readonly src = input<string | null>(null);
  readonly size = input<'sm' | 'md' | 'lg' | 'xl'>('md');
  readonly failed = signal(false);
  readonly letters = computed(() => initials(this.name()));
  readonly photo = computed(() => (this.failed() ? null : this.src()));
  readonly gradient = computed(() => {
    const palettes = [['#12285f', '#1d6cf2'], ['#0e9488', '#22c55e'], ['#6d3bd8', '#a855f7'], ['#ea7a0c', '#f59e0b'], ['#be123c', '#f43f5e'], ['#0369a1', '#38bdf8']];
    const n = (this.name() ?? '').split('').reduce((a, c) => a + c.charCodeAt(0), 0) % palettes.length;
    return `linear-gradient(135deg, ${palettes[n]![0]}, ${palettes[n]![1]})`;
  });
}

/** Numbered pager used on public listing pages. */
@Component({
  selector: 'app-pager',
  imports: [IconComponent],
  template: `
    @if (totalPages() > 1) {
      <nav class="pager" aria-label="Pagination">
        <button type="button" class="pg" [disabled]="page() <= 1" (click)="go(page() - 1)" aria-label="Previous page"><app-icon name="chevron-left" [size]="16" /></button>
        @for (p of pages(); track $index) {
          @if (p === 0) { <span class="pg pg--gap">…</span> }
          @else { <button type="button" class="pg" [class.is-active]="p === page()" (click)="go(p)" [attr.aria-current]="p === page() ? 'page' : null">{{ p }}</button> }
        }
        <button type="button" class="pg" [disabled]="page() >= totalPages()" (click)="go(page() + 1)" aria-label="Next page"><app-icon name="chevron-right" [size]="16" /></button>
      </nav>
    }`,
  styles: [`
    .pager{display:flex;gap:6px;align-items:center;flex-wrap:wrap}
    .pg{min-width:36px;height:36px;border-radius:8px;border:1px solid var(--pp-border);background:#fff;color:var(--pp-ink-700);font-weight:600;cursor:pointer;display:grid;place-items:center;padding:0 8px}
    .pg:hover:not(:disabled){border-color:var(--pp-blue-500);color:var(--pp-blue-600)}
    .pg.is-active{background:var(--pp-blue-600);border-color:var(--pp-blue-600);color:#fff}
    .pg:disabled{opacity:.45;cursor:not-allowed}.pg--gap{border:0;background:none;cursor:default}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PagerComponent {
  readonly page = input(1);
  readonly totalPages = input(1);
  readonly pageChange = output<number>();

  readonly pages = computed(() => {
    const total = this.totalPages(), cur = this.page();
    const set = new Set([1, total, cur - 1, cur, cur + 1].filter(p => p >= 1 && p <= total));
    const sorted = [...set].sort((a, b) => a - b);
    const out: number[] = [];
    sorted.forEach((p, i) => { if (i > 0 && p - sorted[i - 1]! > 1) out.push(0); out.push(p); });
    return out;
  });

  go(p: number): void {
    if (p >= 1 && p <= this.totalPages() && p !== this.page()) this.pageChange.emit(p);
  }
}

/** Admin table footer: "Showing 1–10 of 36", page-size selector and pager. */
@Component({
  selector: 'app-table-footer',
  imports: [PagerComponent],
  template: `
    @if (total() > 0) {
      <div class="tf">
        <span class="muted text-sm">Showing <strong>{{ from() }}–{{ to() }}</strong> of <strong>{{ total() }}</strong></span>
        <div class="tf__right">
          <label class="muted text-sm tf__size">Rows
            <select class="select select-sm" [value]="pageSize()" (change)="pageSizeChange.emit(+$any($event.target).value)" aria-label="Rows per page">
              @for (s of sizes(); track s) { <option [value]="s" [selected]="s === pageSize()">{{ s }}</option> }
            </select>
          </label>
          <app-pager [page]="page()" [totalPages]="totalPages()" (pageChange)="pageChange.emit($event)" />
        </div>
      </div>
    }`,
  styles: [`
    .tf{display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap;padding:12px 16px;border-top:1px solid var(--pp-ink-100)}
    .tf__right{display:flex;align-items:center;gap:14px;flex-wrap:wrap}
    .tf__size{display:inline-flex;align-items:center;gap:8px}
    .select-sm{height:34px;width:76px;font-size:13px;padding:0 28px 0 10px}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class TableFooterComponent {
  readonly page = input(1);
  readonly pageSize = input(10);
  readonly total = input(0);
  readonly sizes = input([10, 25, 50]);
  readonly pageChange = output<number>();
  readonly pageSizeChange = output<number>();
  readonly totalPages = computed(() => Math.max(1, Math.ceil(this.total() / this.pageSize())));
  readonly from = computed(() => (this.page() - 1) * this.pageSize() + 1);
  readonly to = computed(() => Math.min(this.total(), this.page() * this.pageSize()));
}

/** Clickable, accessible sortable column header. sort = "field" (asc) or "-field" (desc). */
@Component({
  selector: 'app-sort-header',
  imports: [IconComponent],
  template: `<button type="button" class="th-sort" [class.is-active]="active()" (click)="toggle()" [attr.aria-label]="'Sort by ' + label()">
    {{ label() }}<app-icon [name]="!active() ? 'selector' : desc() ? 'chevron-down' : 'chevron-up'" [size]="13" /></button>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SortHeaderComponent {
  readonly field = input.required<string>();
  readonly label = input.required<string>();
  readonly sort = input<string | null>(null);
  readonly sortChange = output<string>();
  readonly active = computed(() => (this.sort() ?? '').replace(/^-/, '') === this.field());
  readonly desc = computed(() => (this.sort() ?? '').startsWith('-'));
  toggle(): void { this.sortChange.emit(this.active() && !this.desc() ? '-' + this.field() : this.field()); }
}
