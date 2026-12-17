import {
  ChangeDetectionStrategy, Component, ElementRef, HostListener, effect, inject, input, output, viewChild
} from '@angular/core';
import { AbstractControl } from '@angular/forms';
import { IconComponent } from './icon.component';
import { ConfirmService, NotifyService } from '../../core/services/ui.services';

let modalSeq = 0;

/**
 * Accessible modal dialog (role="dialog", focus moved into the dialog, Esc / backdrop to close, body scroll locked).
 * Usage: <app-modal [open]="open()" title="Add lead" (closed)="open.set(false)"> body <div modal-footer>buttons</div></app-modal>
 */
@Component({
  selector: 'app-modal',
  imports: [IconComponent],
  template: `
    @if (open()) {
      <div class="modal-backdrop" (mousedown)="onBackdrop($event)">
        <div #panel class="modal" role="dialog" aria-modal="true" [attr.aria-labelledby]="titleId" tabindex="-1" [style.--modal-width]="width()">
          <header class="modal__head">
            <div style="flex:1;min-width:0">
              <h2 [id]="titleId">{{ title() }}</h2>
              @if (subtitle()) { <p>{{ subtitle() }}</p> }
            </div>
            <button type="button" class="icon-btn icon-btn--sm icon-btn--plain" aria-label="Close dialog" (click)="closed.emit()"><app-icon name="x" [size]="18" /></button>
          </header>
          <div class="modal__body"><ng-content /></div>
          <footer class="modal__foot"><ng-content select="[modal-footer]" /></footer>
        </div>
      </div>
    }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ModalComponent {
  readonly open = input(false);
  readonly title = input.required<string>();
  readonly subtitle = input<string | null>(null);
  readonly width = input('560px');
  readonly closeOnBackdrop = input(true);
  readonly closed = output<void>();
  readonly titleId = `pp-modal-${++modalSeq}`;
  private readonly panel = viewChild<ElementRef<HTMLElement>>('panel');
  private lastFocus: HTMLElement | null = null;

  constructor() {
    effect(() => {
      const isOpen = this.open();
      if (typeof document === 'undefined') return;
      if (isOpen) {
        this.lastFocus = document.activeElement as HTMLElement | null;
        document.body.style.overflow = 'hidden';
        setTimeout(() => {
          const el = this.panel()?.nativeElement;
          (el?.querySelector<HTMLElement>('[autofocus], input:not([type=hidden]), select, textarea') ?? el)?.focus();
        });
      } else {
        document.body.style.overflow = '';
        this.lastFocus?.focus?.();
      }
    });
  }

  @HostListener('document:keydown.escape')
  onEsc(): void { if (this.open()) this.closed.emit(); }

  onBackdrop(e: MouseEvent): void {
    if (this.closeOnBackdrop() && e.target === e.currentTarget) this.closed.emit();
  }
}

/** Global toast stack — placed once in the root component. */
@Component({
  selector: 'app-toast-host',
  imports: [IconComponent],
  template: `
    <div class="toast-stack" aria-live="polite" aria-atomic="false">
      @for (t of notify.toasts(); track t.id) {
        <div class="toast" [class]="'toast toast--' + t.type" [attr.role]="t.type === 'error' ? 'alert' : 'status'">
          <span class="ico"><app-icon [name]="icon(t.type)" [size]="15" /></span>
          <span class="msg">{{ t.message }}</span>
          <button type="button" aria-label="Dismiss" (click)="notify.dismiss(t.id)"><app-icon name="x" [size]="15" /></button>
        </div>
      }
    </div>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ToastHostComponent {
  readonly notify = inject(NotifyService);
  icon(t: string): string { return t === 'success' ? 'check' : t === 'error' ? 'x' : t === 'warning' ? 'alert' : 'info'; }
}

/** Global confirmation dialog driven by ConfirmService. */
@Component({
  selector: 'app-confirm-host',
  imports: [ModalComponent],
  template: `
    @let p = confirm.pending();
    <app-modal [open]="!!p" [title]="p?.title ?? 'Please confirm'" width="440px" (closed)="confirm.answer(false)">
      <p style="color:var(--pp-ink-700);line-height:1.6;margin:0">{{ p?.message }}</p>
      <div modal-footer>
        <button type="button" class="btn btn--outline" (click)="confirm.answer(false)">{{ p?.cancelText ?? 'Cancel' }}</button>
        <button type="button" class="btn" [class.btn--danger]="p?.danger" [class.btn--primary]="!p?.danger" (click)="confirm.answer(true)">{{ p?.confirmText ?? 'Confirm' }}</button>
      </div>
    </app-modal>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ConfirmHostComponent {
  readonly confirm = inject(ConfirmService);
}

const MESSAGES: Record<string, (e: unknown, label: string) => string> = {
  required: (_e, l) => `${l} is required`,
  email: () => 'Enter a valid email address',
  minlength: (e, l) => `${l} must be at least ${(e as { requiredLength: number }).requiredLength} characters`,
  maxlength: (e, l) => `${l} must be at most ${(e as { requiredLength: number }).requiredLength} characters`,
  min: (e, l) => `${l} must be at least ${(e as { min: number }).min}`,
  max: (e, l) => `${l} must be at most ${(e as { max: number }).max}`,
  pattern: (_e, l) => `Enter a valid ${l.toLowerCase()}`,
  phone: () => 'Enter a valid 10-digit mobile number',
  password: () => 'Use 8+ characters with upper-case, lower-case and a number',
  mismatch: () => 'Passwords do not match',
  future: () => 'Choose a date and time in the future',
  range: (e) => String(e),
  server: (e) => String(e)
};

/** Shows the first validation message for a control once it has been touched. */
@Component({
  selector: 'app-field-error',
  template: `@if (message(); as m) { <span class="error" role="alert">{{ m }}</span> }`,
  changeDetection: ChangeDetectionStrategy.Default
})
export class FieldErrorComponent {
  readonly control = input.required<AbstractControl | null>();
  readonly label = input('This field');

  message(): string | null {
    const c = this.control();
    if (!c || !c.errors || !(c.touched || c.dirty)) return null;
    const [key, val] = Object.entries(c.errors)[0]!;
    return (MESSAGES[key] ?? (() => `${this.label()} is invalid`))(val, this.label());
  }
}
