import { Signal, computed, inject } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Observable, catchError, map, of, scan, startWith, switchMap } from 'rxjs';
import { DataChanges } from '../../../core/services/api.service';
import {
  CUSTOMER_TYPE_LABELS, FOLLOWUP_TYPE_LABELS, FURNISHING_LABELS, LEAD_SOURCE_LABELS, LEAD_STATUS_LABELS, POSSESSION_LABELS, PRIORITY_LABELS,
  PROPERTY_STATUS_LABELS, PROPERTY_TYPE_LABELS, PURPOSE_LABELS, VISIT_STATUS_LABELS, options
} from '../../../core/utils/format';

/** Ready-made option lists for every enum (used by native <select>s). */
export const OPTS = {
  propertyType: options(PROPERTY_TYPE_LABELS),
  purpose: options(PURPOSE_LABELS),
  furnishing: options(FURNISHING_LABELS),
  possession: options(POSSESSION_LABELS),
  propertyStatus: options(PROPERTY_STATUS_LABELS),
  leadStatus: options(LEAD_STATUS_LABELS),
  leadStatusOpen: options(LEAD_STATUS_LABELS).filter(o => o.id !== 'Converted' && o.id !== 'Lost'),
  leadSource: options(LEAD_SOURCE_LABELS),
  priority: options(PRIORITY_LABELS),
  customerType: options(CUSTOMER_TYPE_LABELS),
  visitStatus: options(VISIT_STATUS_LABELS),
  followUpType: options(FOLLOWUP_TYPE_LABELS),
  bhk: [1, 2, 3, 4, 5, 6].map(b => ({ id: b, name: `${b} BHK` })),
  facing: ['East', 'West', 'North', 'South', 'North-East', 'North-West', 'South-East', 'South-West'],
};

export interface LoadState<T> { status: 'loading' | 'ready' | 'error'; data: T | null; }

/**
 * Loads data for a screen and re-loads whenever `params` change or any data is saved through the API.
 * Keeps the previous data visible while re-loading (no flicker). Must be called in an injection context.
 */
export function loadOnChange<P, T>(params: Signal<P>, load: (p: P) => Observable<T>): Signal<LoadState<T>> {
  const store = inject(DataChanges);
  const trigger = computed(() => ({ p: params(), v: store.changes() }));
  return toSignal(
    toObservable(trigger).pipe(
      switchMap(({ p }) => load(p).pipe(
        map(data => ({ status: 'ready' as const, data })),
        catchError(() => of({ status: 'error' as const, data: null })),
        startWith({ status: 'loading' as const, data: null })
      )),
      scan((prev: LoadState<T>, next: LoadState<T>) => (next.status === 'loading' ? { status: 'loading', data: prev.data } : next), { status: 'loading', data: null } as LoadState<T>)
    ),
    { initialValue: { status: 'loading', data: null } as LoadState<T> }
  );
}

/** Next follow-up slot: N hours ahead, rounded, kept within 10:00–19:00. */
export function defaultFollowUpDate(hoursAhead = 24): Date {
  const d = new Date(Date.now() + hoursAhead * 3600_000);
  d.setMinutes(0, 0, 0);
  if (d.getHours() < 10) d.setHours(10);
  if (d.getHours() > 19) { d.setDate(d.getDate() + 1); d.setHours(10); }
  return d;
}

/** Converts '' from a <select> / number input to null. */
export const nullIfEmpty = <T>(v: T | '' | null | undefined): T | null => (v === '' || v === undefined ? null : v);
