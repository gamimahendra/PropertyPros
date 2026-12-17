import { AbstractControl, FormGroup, ValidationErrors, ValidatorFn } from '@angular/forms';

/** Reusable Reactive Forms validators. */
export const AppValidators = {
  /** Indian mobile / landline: 10–13 digits, optional +91, spaces or dashes. */
  phone: ((c: AbstractControl): ValidationErrors | null => {
    const v = (c.value ?? '').toString().trim();
    if (!v) return null;
    const digits = v.replace(/\D/g, '');
    return /^[+]?[\d\s-]+$/.test(v) && digits.length >= 10 && digits.length <= 13 ? null : { phone: true };
  }) as ValidatorFn,

  /** At least 8 chars with upper, lower and a digit. */
  password: ((c: AbstractControl): ValidationErrors | null => {
    const v = (c.value ?? '') as string;
    if (!v) return null;
    return /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,}$/.test(v) ? null : { password: true };
  }) as ValidatorFn,

  /** Stricter email than Validators.email (requires a dot in the domain). */
  email: ((c: AbstractControl): ValidationErrors | null => {
    const v = (c.value ?? '').toString().trim();
    return !v || /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/.test(v) ? null : { email: true };
  }) as ValidatorFn,

  /** Value must be a date/time in the future. */
  future: ((c: AbstractControl): ValidationErrors | null => {
    if (!c.value) return null;
    const t = new Date(c.value).getTime();
    return isNaN(t) || t < Date.now() - 60_000 ? { future: true } : null;
  }) as ValidatorFn,

  /** Group validator: `confirm` must equal `password`. */
  match(a: string, b: string): ValidatorFn {
    return (g: AbstractControl): ValidationErrors | null => {
      const ctrl = (g as FormGroup).controls[b];
      if (!ctrl) return null;
      const mismatch = (g as FormGroup).controls[a]?.value !== ctrl.value;
      const errs = { ...(ctrl.errors ?? {}) };
      if (mismatch && ctrl.value) errs['mismatch'] = true; else delete errs['mismatch'];
      ctrl.setErrors(Object.keys(errs).length ? errs : null);
      return null;
    };
  },

  /** Group validator: min ≤ max (e.g. budget range). */
  range(min: string, max: string, message = 'Minimum cannot exceed maximum'): ValidatorFn {
    return (g: AbstractControl): ValidationErrors | null => {
      const lo = (g as FormGroup).controls[min], hi = (g as FormGroup).controls[max];
      if (!lo || !hi) return null;
      const bad = lo.value != null && hi.value != null && lo.value !== '' && hi.value !== '' && +lo.value > +hi.value;
      const errs = { ...(lo.errors ?? {}) };
      if (bad) errs['range'] = message; else delete errs['range'];
      lo.setErrors(Object.keys(errs).length ? errs : null);
      return null;
    };
  }
};

/** Applies field errors returned by a service (e.g. "phone already used") onto form controls. */
export function applyServerErrors(form: FormGroup, errors: Record<string, string>): void {
  for (const [key, msg] of Object.entries(errors)) {
    const c = form.get(key);
    if (c) { c.setErrors({ ...(c.errors ?? {}), server: msg }); c.markAsTouched(); }
  }
}

/** Converts an ISO string to the value format of <input type="datetime-local">. */
export function toLocalInput(iso: string | Date | null | undefined): string {
  if (!iso) return '';
  const d = new Date(iso);
  if (isNaN(d.getTime())) return '';
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

/** Converts an ISO string to <input type="date"> format. */
export function toDateInput(iso: string | Date | null | undefined): string {
  return toLocalInput(iso).slice(0, 10);
}

/** Next sensible business slot (tomorrow 11:00 by default). */
export function defaultSlot(daysAhead = 1, hour = 11): string {
  const d = new Date();
  d.setDate(d.getDate() + daysAhead);
  d.setHours(hour, 0, 0, 0);
  return toLocalInput(d);
}
