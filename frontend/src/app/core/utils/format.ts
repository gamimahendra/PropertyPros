import {
  CustomerType, FollowUpType, FurnishingType, LeadPriority, LeadSource, LeadStatus, NearbyCategory,
  PossessionStatus, PropertyCard, PropertyDetail, PropertyPurpose, PropertyStatus, PropertyType, SiteVisitStatus
} from '../models/models';

export type PriceStyle = 'lakh' | 'full';
export type AreaUnit = 'sqft' | 'sqm' | 'sqyd';
/** sq.ft per one unit — areas are always stored in sq.ft and converted for display / entry. */
export const AREA_UNITS: Record<AreaUnit, { label: string; sqft: number }> = {
  sqft: { label: 'sq.ft', sqft: 1 }, sqm: { label: 'sq.m', sqft: 10.7639 }, sqyd: { label: 'sq.yd', sqft: 9 }
};
export const toSqFt = (v: number, unit: AreaUnit) => Math.round(v * AREA_UNITS[unit].sqft);
export const fromSqFt = (v: number, unit: AreaUnit) => Math.round((v / AREA_UNITS[unit].sqft) * 100) / 100;

/**
 * Display preferences chosen in Admin → Settings (applied by SettingsService at start-up and when saved).
 * Kept as a plain module object so the pure format helpers below can read it.
 */
export const DISPLAY: { priceStyle: PriceStyle; areaUnit: AreaUnit } = { priceStyle: 'lakh', areaUnit: 'sqft' };

/** ₹ 52 Lakh · ₹ 1.25 Cr · ₹ 25,000 — Indian numbering (or ₹ 52,00,000 when "full amounts" is chosen in Settings). */
export function formatPrice(amount: number | null | undefined, opts: { short?: boolean; perMonth?: boolean } = {}): string {
  if (amount === null || amount === undefined || isNaN(amount)) return '—';
  let text: string;
  if (DISPLAY.priceStyle === 'full') text = '₹ ' + amount.toLocaleString('en-IN', { maximumFractionDigits: 0 });
  else if (amount >= 1_00_00_000) text = `₹ ${trimNum(amount / 1_00_00_000)} Cr`;
  else if (amount >= 1_00_000) text = `₹ ${trimNum(amount / 1_00_000)} ${opts.short ? 'L' : 'Lakh'}`;
  else text = '₹ ' + amount.toLocaleString('en-IN', { maximumFractionDigits: 0 });
  return opts.perMonth ? `${text} / month` : text;
}

/** Compact marker label: 52L, 1.25 Cr, 25K. */
export function formatPriceShort(amount: number): string {
  if (amount >= 1_00_00_000) return `₹${trimNum(amount / 1_00_00_000)} Cr`;
  if (amount >= 1_00_000) return `₹${trimNum(amount / 1_00_000)}L`;
  if (amount >= 1000) return `₹${trimNum(amount / 1000)}K`;
  return `₹${amount}`;
}

export function listingPrice(p: Pick<PropertyCard, 'price' | 'purpose'>): string {
  return formatPrice(p.price, { perMonth: p.purpose === 'Rent' });
}

function trimNum(v: number): string {
  return (Math.round(v * 100) / 100).toString();
}

export function formatNumber(v: number | null | undefined): string {
  return v === null || v === undefined ? '—' : v.toLocaleString('en-IN');
}

/** Formats an area stored in sq.ft using the display unit chosen in Settings. */
export function formatArea(v: number | null | undefined, unit: AreaUnit = DISPLAY.areaUnit): string {
  return v ? `${fromSqFt(v, unit).toLocaleString('en-IN', { maximumFractionDigits: unit === 'sqft' ? 0 : 1 })} ${AREA_UNITS[unit].label}` : '—';
}

export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

export function initials(name: string | null | undefined): string {
  if (!name) return '?';
  return name.split(/\s+/).filter(Boolean).slice(0, 2).map(p => p[0]!.toUpperCase()).join('');
}

/** Builds a wa.me deep link with a pre-filled message. */
export function whatsappLink(phone: string | null | undefined, message: string): string {
  const digits = (phone ?? '').replace(/\D/g, '');
  const number = digits.length === 10 ? `91${digits}` : digits;
  return `https://wa.me/${number}?text=${encodeURIComponent(message)}`;
}

export function telLink(phone: string | null | undefined): string {
  return `tel:${(phone ?? '').replace(/[^\d+]/g, '')}`;
}

export function mailLink(email: string | null | undefined, subject = ''): string {
  return `mailto:${email ?? ''}${subject ? `?subject=${encodeURIComponent(subject)}` : ''}`;
}

/** Resolves media URLs (local assets, uploaded data URLs, Unsplash) and requests a suitable width from Unsplash. */
export function imageUrl(url: string | null | undefined, width = 800): string {
  if (!url) return PLACEHOLDER_IMAGE;
  if (url.startsWith('/assets/')) return url.slice(1);
  if (url.includes('images.unsplash.com')) return url.replace(/([?&])w=\d+/, `$1w=${width}`);
  return url;
}

export const PLACEHOLDER_IMAGE = 'assets/img/property-placeholder.svg';

export function propertyHeadline(p: Pick<PropertyCard, 'bhk' | 'propertyType' | 'title'>): string {
  return p.title;
}

export function timeAgo(iso: string | null | undefined): string {
  if (!iso) return '—';
  const diff = (Date.now() - new Date(iso).getTime()) / 1000;
  const abs = Math.abs(diff);
  const fmt = (n: number, u: string) => `${Math.round(n)} ${u}${Math.round(n) === 1 ? '' : 's'}`;
  let text: string;
  if (abs < 60) text = 'just now';
  else if (abs < 3600) text = fmt(abs / 60, 'min');
  else if (abs < 86400) text = fmt(abs / 3600, 'hour');
  else if (abs < 86400 * 30) text = fmt(abs / 86400, 'day');
  else if (abs < 86400 * 365) text = fmt(abs / (86400 * 30), 'month');
  else text = fmt(abs / (86400 * 365), 'year');
  if (text === 'just now') return text;
  return diff >= 0 ? `${text} ago` : `in ${text}`;
}

export function isToday(iso: string): boolean {
  const d = new Date(iso);
  const n = new Date();
  return d.getFullYear() === n.getFullYear() && d.getMonth() === n.getMonth() && d.getDate() === n.getDate();
}

// ───────────────────────── Labels ─────────────────────────

export const PROPERTY_TYPE_LABELS: Record<PropertyType, string> = {
  Apartment: 'Apartment', Villa: 'Villa', IndependentHouse: 'Independent House', Penthouse: 'Penthouse',
  Plot: 'Plot / Land', Office: 'Office Space', Shop: 'Shop / Showroom', Warehouse: 'Warehouse'
};
export const PURPOSE_LABELS: Record<PropertyPurpose, string> = { Sale: 'For Sale', Rent: 'For Rent' };
export const FURNISHING_LABELS: Record<FurnishingType, string> = { Unfurnished: 'Unfurnished', SemiFurnished: 'Semi Furnished', FullyFurnished: 'Fully Furnished' };
export const POSSESSION_LABELS: Record<PossessionStatus, string> = { ReadyToMove: 'Ready to Move', UnderConstruction: 'Under Construction' };
export const PROPERTY_STATUS_LABELS: Record<PropertyStatus, string> = { Draft: 'Draft', Available: 'Available', UnderOffer: 'Under Offer', Sold: 'Sold', Rented: 'Rented', Inactive: 'Inactive' };
export const LEAD_STATUS_LABELS: Record<LeadStatus, string> = {
  New: 'New', Contacted: 'Contacted', Interested: 'Interested', SiteVisit: 'Site Visit', Negotiation: 'Negotiation', Converted: 'Converted', Lost: 'Lost'
};
export const LEAD_SOURCE_LABELS: Record<LeadSource, string> = {
  Website: 'Website', WhatsApp: 'WhatsApp', Direct: 'Direct / Walk-in', Google: 'Google', Facebook: 'Facebook', Referral: 'Referral', PropertyPortal: 'Property Portal', Other: 'Other'
};
export const PRIORITY_LABELS: Record<LeadPriority, string> = { Low: 'Low', Medium: 'Medium', High: 'High', Hot: 'Hot' };
export const CUSTOMER_TYPE_LABELS: Record<CustomerType, string> = { Buyer: 'Buyer', Seller: 'Seller', Tenant: 'Tenant', Landlord: 'Landlord', Investor: 'Investor' };
export const VISIT_STATUS_LABELS: Record<SiteVisitStatus, string> = { Scheduled: 'Scheduled', Confirmed: 'Confirmed', Completed: 'Completed', Cancelled: 'Cancelled', NoShow: 'No Show' };
export const FOLLOWUP_TYPE_LABELS: Record<FollowUpType, string> = { Call: 'Call', WhatsApp: 'WhatsApp', Email: 'Email', Meeting: 'Meeting' };
export const NEARBY_LABELS: Record<NearbyCategory, string> = { School: 'Schools', Hospital: 'Hospitals', Metro: 'Metro', Mall: 'Malls' };

/** Statuses that make a listing visible on the public website. */
export const PUBLIC_STATUSES: PropertyStatus[] = ['Available', 'UnderOffer'];

export const LEAD_PIPELINE: LeadStatus[] = ['New', 'Contacted', 'Interested', 'SiteVisit', 'Negotiation', 'Converted', 'Lost'];
export const RESIDENTIAL_TYPES: PropertyType[] = ['Apartment', 'Villa', 'IndependentHouse', 'Penthouse'];
export const COMMERCIAL_TYPES: PropertyType[] = ['Office', 'Shop', 'Warehouse'];

/** Turns a label map into { id, name } option lists for native selects. */
export function options<T extends string>(labels: Record<T, string>): { id: T; name: string }[] {
  return (Object.keys(labels) as T[]).map(id => ({ id, name: labels[id] }));
}

export function propertyBadge(p: Pick<PropertyCard, 'purpose' | 'propertyType' | 'isFeatured' | 'isProject' | 'status'>): { text: string; cls: string } {
  if (p.status === 'Sold') return { text: 'Sold', cls: 'badge--solid-red' };
  if (p.status === 'Rented') return { text: 'Rented', cls: 'badge--solid-gray' };
  if (p.status === 'UnderOffer') return { text: 'Under Offer', cls: 'badge--solid-orange' };
  if (p.isProject) return { text: 'New Launch', cls: 'badge--solid-navy' };
  if (COMMERCIAL_TYPES.includes(p.propertyType)) return { text: 'Commercial', cls: 'badge--solid-purple' };
  if (p.isFeatured) return { text: 'Premium', cls: 'badge--solid-orange' };
  return p.purpose === 'Rent' ? { text: 'For Rent', cls: 'badge--solid-blue' } : { text: 'For Sale', cls: 'badge--solid-green' };
}

export function bhkLabel(p: Pick<PropertyDetail, 'bhk' | 'propertyType'>): string {
  return p.bhk ? `${p.bhk} BHK` : PROPERTY_TYPE_LABELS[p.propertyType];
}

export function toIso(d: Date | string | null | undefined): string | null {
  if (!d) return null;
  return (d instanceof Date ? d : new Date(d)).toISOString();
}

/** End-of-day exclusive bound for a date picked in the UI (start of the following local day). */
export function endOfDayIso(d: Date | string | null | undefined): string | null {
  if (!d) return null;
  const x = new Date(d);
  x.setHours(0, 0, 0, 0);
  x.setDate(x.getDate() + 1);
  return x.toISOString();
}
