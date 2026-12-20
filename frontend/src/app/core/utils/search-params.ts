import { Params } from '@angular/router';
import { FurnishingType, PossessionStatus, PropertyPurpose, PropertySearchQuery, PropertyType } from '../models/models';

/** Serialises a search query into compact, shareable URL params (comma-separated lists). */
export function queryToParams(q: PropertySearchQuery): Params {
  const p: Params = {};
  const set = (k: string, v: unknown) => { if (v !== null && v !== undefined && v !== '' && !(Array.isArray(v) && v.length === 0) && v !== false) p[k] = Array.isArray(v) ? v.join(',') : String(v); };
  set('q', q.q?.trim());
  set('purpose', q.purpose);
  set('category', q.category);
  set('isProject', q.isProject ? 'true' : null);
  set('types', q.types);
  set('localityIds', q.localityIds);
  set('location', q.location);
  set('minPrice', q.minPrice);
  set('maxPrice', q.maxPrice);
  set('bhk', q.bhk);
  set('minArea', q.minArea);
  set('maxArea', q.maxArea);
  set('furnishing', q.furnishing);
  set('amenityIds', q.amenityIds);
  set('possession', q.possession);
  set('verified', q.verified ? 'true' : null);
  set('agentId', q.agentId);
  if (q.sort && q.sort !== 'latest') set('sort', q.sort);
  if (q.page && q.page > 1) set('page', q.page);
  return p;
}

export function paramsToQuery(p: Params): PropertySearchQuery {
  const list = (k: string) => (p[k] ? String(p[k]).split(',').filter(Boolean) : []);
  const nums = (k: string) => list(k).map(Number).filter(n => !isNaN(n));
  const num = (k: string) => (p[k] !== undefined && p[k] !== '' && !isNaN(+p[k]) ? +p[k] : null);
  return {
    q: p['q'] ?? '',
    purpose: (p['purpose'] as PropertyPurpose) ?? null,
    category: (p['category'] as 'residential' | 'commercial') ?? null,
    isProject: p['isProject'] === 'true' ? true : null,
    types: list('types') as PropertyType[],
    localityIds: nums('localityIds'),
    location: p['location'] ?? '',
    minPrice: num('minPrice'),
    maxPrice: num('maxPrice'),
    bhk: nums('bhk'),
    minArea: num('minArea'),
    maxArea: num('maxArea'),
    furnishing: list('furnishing') as FurnishingType[],
    amenityIds: nums('amenityIds'),
    possession: (p['possession'] as PossessionStatus) ?? null,
    verified: p['verified'] === 'true' ? true : null,
    agentId: num('agentId'),
    sort: p['sort'] ?? 'latest',
    page: num('page') ?? 1,
  };
}

export const EMPTY_QUERY: PropertySearchQuery = paramsToQuery({});

export interface BudgetOption { id: string; name: string; min: number | null; max: number | null; }

export const SALE_BUDGETS: BudgetOption[] = [
  { id: 'any', name: 'Any budget', min: null, max: null },
  { id: '0-30', name: 'Under ₹ 30 L', min: null, max: 3_000_000 },
  { id: '30-60', name: '₹ 30 L – 60 L', min: 3_000_000, max: 6_000_000 },
  { id: '60-100', name: '₹ 60 L – 1 Cr', min: 6_000_000, max: 10_000_000 },
  { id: '100-200', name: '₹ 1 Cr – 2 Cr', min: 10_000_000, max: 20_000_000 },
  { id: '200+', name: 'Above ₹ 2 Cr', min: 20_000_000, max: null },
];

export const RENT_BUDGETS: BudgetOption[] = [
  { id: 'any', name: 'Any budget', min: null, max: null },
  { id: '0-15', name: 'Under ₹ 15,000', min: null, max: 15_000 },
  { id: '15-30', name: '₹ 15K – 30K', min: 15_000, max: 30_000 },
  { id: '30-60', name: '₹ 30K – 60K', min: 30_000, max: 60_000 },
  { id: '60+', name: 'Above ₹ 60,000', min: 60_000, max: null },
];
