import {
  ChangeDetectionStrategy, Component, ElementRef, HostListener, computed, forwardRef, inject, input, signal
} from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { IconComponent } from './icon.component';
import { PickerItem } from '../../core/models/models';

let seq = 0;

/**
 * Searchable single-select (accessible combobox, WAI-ARIA pattern) that works with Reactive Forms.
 * <app-picker formControlName="customerId" [items]="customers()" placeholder="Search customer…" />
 */
@Component({
  selector: 'app-picker',
  imports: [IconComponent],
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => PickerComponent), multi: true }],
  template: `
    <div class="pk" [class.is-open]="open()" [class.is-disabled]="disabled()">
      <input #box class="input" [id]="inputId()" role="combobox" [attr.aria-expanded]="open()" [attr.aria-controls]="listId" aria-autocomplete="list"
             [attr.aria-activedescendant]="open() && active() >= 0 ? listId + '-' + active() : null"
             [value]="open() ? term() : selectedLabel()" [placeholder]="placeholder()" [disabled]="disabled()" autocomplete="off"
             (focus)="openList()" (input)="onInput($any($event.target).value)" (keydown)="onKey($event)" (blur)="onBlur()" />
      @if (value() !== null && !disabled() && clearable()) {
        <button type="button" class="pk__clear" aria-label="Clear selection" (mousedown)="$event.preventDefault()" (click)="pick(null)"><app-icon name="x" [size]="14" /></button>
      }
      <app-icon name="chevron-down" [size]="16" class="pk__chev" />
      @if (open()) {
        <ul class="pk__list" role="listbox" [id]="listId">
          @for (it of filtered(); track it.id; let i = $index) {
            <li role="option" [id]="listId + '-' + i" [attr.aria-selected]="it.id === value()" [class.is-active]="i === active()" [class.is-selected]="it.id === value()"
                (mousedown)="$event.preventDefault()" (click)="pick(it.id)" (mouseenter)="active.set(i)">
              <span class="t">{{ it.name }}</span>
              @if (it.subtitle) { <span class="s">{{ it.subtitle }}</span> }
            </li>
          } @empty {
            <li class="pk__empty">No matches</li>
          }
        </ul>
      }
    </div>`,
  styles: [`
    :host{display:block;min-width:0}
    .pk{position:relative}
    .pk .input{padding-right:58px}
    .pk__chev{position:absolute;right:10px;top:50%;transform:translateY(-50%);color:var(--pp-ink-500);pointer-events:none}
    .pk__clear{position:absolute;right:30px;top:50%;transform:translateY(-50%);border:0;background:none;color:var(--pp-ink-400);cursor:pointer;display:grid;padding:4px}
    .pk__clear:hover{color:var(--pp-ink-700)}
    .pk__list{position:absolute;left:0;right:0;top:calc(100% + 4px);z-index:60;max-height:260px;overflow:auto;margin:0;padding:6px;list-style:none;
      background:#fff;border:1px solid var(--pp-border);border-radius:10px;box-shadow:var(--pp-shadow-md)}
    li{padding:8px 10px;border-radius:6px;cursor:pointer;display:flex;flex-direction:column;gap:1px}
    li.is-active{background:var(--pp-ink-50)} li.is-selected .t{color:var(--pp-blue-700);font-weight:600}
    .t{font-size:var(--pp-text-sm);color:var(--pp-ink-900)} .s{font-size:12px;color:var(--pp-ink-500)}
    .pk__empty{color:var(--pp-ink-500);cursor:default;font-size:var(--pp-text-sm)}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PickerComponent implements ControlValueAccessor {
  readonly items = input<PickerItem[]>([]);
  readonly placeholder = input('Search…');
  readonly clearable = input(true);
  readonly inputId = input(`pk-${++seq}`);
  readonly listId = `pk-list-${seq}`;
  private readonly host = inject(ElementRef<HTMLElement>);

  readonly value = signal<number | null>(null);
  readonly term = signal('');
  readonly open = signal(false);
  readonly active = signal(0);
  readonly disabled = signal(false);
  readonly selectedLabel = computed(() => this.items().find(i => i.id === this.value())?.name ?? '');
  readonly filtered = computed(() => {
    const t = this.term().trim().toLowerCase();
    const list = t ? this.items().filter(i => i.name.toLowerCase().includes(t) || (i.subtitle ?? '').toLowerCase().includes(t)) : this.items();
    return list.slice(0, 80);
  });

  private onChange: (v: number | null) => void = () => undefined;
  private onTouched: () => void = () => undefined;

  writeValue(v: number | null): void { this.value.set(v ?? null); }
  registerOnChange(fn: (v: number | null) => void): void { this.onChange = fn; }
  registerOnTouched(fn: () => void): void { this.onTouched = fn; }
  setDisabledState(d: boolean): void { this.disabled.set(d); }

  openList(): void { if (this.disabled()) return; this.term.set(''); this.active.set(Math.max(0, this.filtered().findIndex(i => i.id === this.value()))); this.open.set(true); }
  onInput(v: string): void { this.term.set(v); this.active.set(0); this.open.set(true); }
  onBlur(): void { this.open.set(false); this.onTouched(); }

  pick(id: number | null): void {
    this.value.set(id);
    this.onChange(id);
    this.open.set(false);
    this.term.set('');
  }

  onKey(e: KeyboardEvent): void {
    const n = this.filtered().length;
    if (e.key === 'ArrowDown') { e.preventDefault(); if (!this.open()) this.openList(); else this.active.set(Math.min(n - 1, this.active() + 1)); }
    else if (e.key === 'ArrowUp') { e.preventDefault(); this.active.set(Math.max(0, this.active() - 1)); }
    else if (e.key === 'Enter' && this.open()) { e.preventDefault(); const it = this.filtered()[this.active()]; if (it) this.pick(it.id); }
    else if (e.key === 'Escape') { if (this.open()) { e.stopPropagation(); this.open.set(false); } }
  }

  @HostListener('document:mousedown', ['$event'])
  outside(e: MouseEvent): void { if (this.open() && !this.host.nativeElement.contains(e.target as Node)) this.open.set(false); }
}
