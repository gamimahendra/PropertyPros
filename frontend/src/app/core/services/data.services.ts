import { newSubmissionId } from '../utils/submission-id';
import { Injectable, inject } from '@angular/core';
import { HttpContext } from '@angular/common/http';
import { Observable, concatMap, from, map, of, switchMap, tap, toArray } from 'rxjs';
import {
  ActivityLogEntry, AdminLookups, AgentCard, AgentItem, AgentProfile, AgentUpsert, Amenity, AppNotification, CustomerDetail, CustomerItem, CustomerProfile,
  CustomerType, CustomerUpsert, Dashboard, DashboardPeriod, Deal, FollowUp, FollowUpSummary, FollowUpType, FollowUpUpsert, LeadActivity, LeadDetail,
  LeadItem, LeadPriority, LeadSource, LeadStatus, LeadUpsert, Locality, Media, NearbyCategory, NearbyPlace, PagedResult, PickerItem, PipelineStage,
  PropertyCard, PropertyDetail, PropertySearchQuery, PropertyStatus, PropertyUpsert, PublicLookups, PublicSubmitResult, SiteStats, SiteVisit,
  SiteVisitStatus, SiteVisitUpsert
} from '../models/models';
import { PUBLIC_STATUSES } from '../utils/format';
import { ApiClient, DataChanges, NO_REFRESH, dataUrlToBlob, extensionFor } from './api.service';

/*
 * Typed data services backed by the PropertyPro ASP.NET Core Web API (SQL Server).
 * Method names and view-model shapes are unchanged from the Phase 1–3 demo store, so screens did not change.
 * Permissions and agent data scoping are enforced by the API; the UI only hides what a role cannot use.
 */

const iso = (d: Date | string | null | undefined): string | null => (d ? new Date(d).toISOString() : null);
export interface LeadMailStatus { id: number; audience: string; status: string; attempts: number; error: string; }
const quiet = () => new HttpContext().set(NO_REFRESH, true);

// ══════════════════════ Public website ══════════════════════

@Injectable({ providedIn: 'root' })
export class PublicApi {
  private readonly api = inject(ApiClient);

  search(q: PropertySearchQuery): Observable<PagedResult<PropertyCard>> {
    return this.api.get('/public/properties', searchParams(q));
  }

  /** Public detail by slug or id (counts a view). Sold / rented listings stay viewable so shared links keep working. */
  property(slugOrId: string | number): Observable<PropertyDetail> {
    return this.api.get(`/public/properties/${encodeURIComponent(String(slugOrId))}`);
  }

  featured(take = 6): Observable<PropertyCard[]> {
    return this.api.get('/public/featured', { take });
  }

  similar(id: number, take = 4): Observable<PropertyCard[]> {
    return this.api.get(`/public/properties/${id}/similar`, { take });
  }

  compare(ids: number[]): Observable<PropertyDetail[]> {
    return ids.length ? this.api.get('/public/compare', { ids: ids.slice(0, 3) }) : of([]);
  }

  /** Cards for saved / compared ids (only listings still published on the website are returned). */
  byIds(ids: number[]): Observable<PropertyCard[]> {
    if (!ids.length) return of([]);
    return this.api.get<PagedResult<PropertyCard>>('/public/properties', { ids, pageSize: Math.min(ids.length, 200) })
      .pipe(map(r => ids.map(id => r.items.find(p => p.id === id)).filter((p): p is PropertyCard => !!p)));
  }

  nearby(lat: number, lng: number, category?: NearbyCategory | null, radiusKm = 4): Observable<NearbyPlace[]> {
    return this.api.get('/public/nearby', { lat, lng, category, radiusKm });
  }

  agents(): Observable<AgentCard[]> { return this.api.get('/public/agents'); }
  agent(id: number): Observable<AgentCard> { return this.api.get(`/public/agents/${id}`); }
  lookups(): Observable<PublicLookups> { return this.api.get('/public/lookups'); }
  stats(): Observable<SiteStats> { return this.api.get('/public/stats'); }

  // ── Public forms → the API creates (or re-uses) the customer, a lead and a call-back follow-up ──

  enquiry(body: { name: string; phone: string; email?: string | null; message?: string | null; propertyId?: number | null; website?: string | null }): Observable<PublicSubmitResult> {
    return this.api.post('/public/enquiries', { ...body, email: body.email || null, source: 'Website' }, quiet());
  }

  visitRequest(body: { name: string; phone: string; email?: string | null; propertyId: number; preferredDate: string; message?: string | null; website?: string | null }): Observable<PublicSubmitResult> {
    return this.api.post('/public/visit-requests', { ...body, email: body.email || null, preferredDate: iso(body.preferredDate) }, quiet());
  }

  listProperty(body: { name: string; phone: string; email?: string | null; purpose: string; propertyType: string; locality: string; expectedPrice?: number | null; details?: string | null; bhk?: number | null; areaSqFt?: number | null; website?: string | null }): Observable<PublicSubmitResult> {
    const { locality, ...rest } = body;
    return this.api.post('/public/list-property', { ...rest, email: body.email || null, location: locality }, quiet());
  }

  contact(body: { name: string; phone: string; email?: string | null; subject?: string | null; message: string; website?: string | null }): Observable<PublicSubmitResult> {
    return this.api.post('/public/contact', { ...body, email: body.email || null, subject: body.subject?.trim() || 'Website enquiry' }, quiet());
  }
}

/** Query string for property search (shared by the public and admin lists). */
function searchParams(q: PropertySearchQuery): object {
  return {
    q: q.q, purpose: q.purpose, category: q.category, types: q.types, localityIds: q.localityIds, location: q.location,
    minPrice: q.minPrice, maxPrice: q.maxPrice, bhk: q.bhk, minArea: q.minArea, maxArea: q.maxArea, furnishing: q.furnishing,
    amenityIds: q.amenityIds, possession: q.possession, verified: q.verified, featured: q.featured, isProject: q.isProject,
    north: q.north, south: q.south, east: q.east, west: q.west, ids: q.ids, status: q.status, agentId: q.agentId,
    sort: q.sort, page: q.page, pageSize: q.pageSize
  };
}

// ══════════════════════ Admin: properties ══════════════════════

@Injectable({ providedIn: 'root' })
export class PropertyApi {
  private readonly api = inject(ApiClient);
  private readonly changes = inject(DataChanges);

  list(q: PropertySearchQuery): Observable<PagedResult<PropertyCard>> {
    return this.api.get('/properties', { ...searchParams(q), pageSize: q.pageSize ?? 10 });
  }

  counts(): Observable<Record<PropertyStatus | 'All', number>> { return this.api.get('/properties/counts'); }
  get(id: number): Observable<PropertyDetail> { return this.api.get(`/properties/${id}`); }

  /**
   * Saves the listing, then its gallery:
   * 1. POST/PUT the property (as Draft first when it should go live but its photos are not on the server yet);
   * 2. upload new photos / floor plans (multipart, validated by the server);
   * 3. PUT media/sync — removes deleted media and stores captions, order and the cover image;
   * 4. PATCH the status to publish when step 1 saved it as Draft.
   */
  newSubmissionId = newSubmissionId;

  create(dto: PropertyUpsert, submissionId = this.newSubmissionId()): Observable<PropertyDetail> { return this.save(null, dto, submissionId); }
  update(id: number, dto: PropertyUpsert): Observable<PropertyDetail> { return this.save(id, dto); }

  private save(id: number | null, dto: PropertyUpsert, submissionId?: string): Observable<PropertyDetail> {
    const media = dto.media ?? [];
    const isUpload = (m: Media) => m.url.startsWith('data:');
    const pending = media.filter(isUpload);
    const keptImages = media.filter(m => !isUpload(m) && m.id > 0 && m.mediaType === 'Image').length;
    const wantsPublic = PUBLIC_STATUSES.includes(dto.status);
    const saveAs: PropertyStatus = wantsPublic && pending.length && (id === null || keptImages === 0) ? 'Draft' : dto.status;
    const body = this.body({ ...dto, status: saveAs });

    const saved$ = id === null ? this.api.post<PropertyDetail>(`/properties?submissionId=${submissionId}`, body, quiet()) : this.api.put<PropertyDetail>(`/properties/${id}`, body, quiet());
    return saved$.pipe(
      switchMap(p => {
        // upload new files one by one (keeps memory low and the order predictable)
        const uploads$ = pending.length
          ? from(pending).pipe(concatMap(m => this.uploadMedia(p.id, m).pipe(map(r => [m.id, r.id] as const))), toArray())
          : of([] as (readonly [number, number])[]);
        return uploads$.pipe(
          switchMap(pairs => {
            const ids = new Map(pairs);
            const items = media.map(m => ({ id: ids.get(m.id) ?? m.id, caption: m.caption, isCover: m.isCover })).filter(i => i.id > 0);
            return this.api.put(`/properties/${p.id}/media/sync`, { items }, quiet());
          }),
          switchMap(() => (saveAs !== dto.status ? this.api.patch(`/properties/${p.id}/status`, { status: dto.status }, quiet()) : of(null))),
          switchMap(() => this.api.get<PropertyDetail>(`/properties/${p.id}`)),
          tap(() => this.changes.bump())   // one refresh for the whole save, not one per request
        );
      })
    );
  }

  private uploadMedia(propertyId: number, m: Media): Observable<Media> {
    const blob = dataUrlToBlob(m.url);
    const name = (m.caption || (m.mediaType === 'FloorPlan' ? 'floor-plan' : 'photo')).replace(/[^\w\- ]+/g, '').trim().slice(0, 60) || 'photo';
    const form = new FormData();
    form.append('file', blob, name + extensionFor(blob.type));
    form.append('mediaType', m.mediaType);
    if (m.caption) form.append('caption', m.caption);
    return this.api.upload<Media>(`/properties/${propertyId}/media`, form, quiet());
  }

  private body(d: PropertyUpsert): object {
    const { media: _media, ...rest } = d;
    return {
      ...rest, possessionDate: iso(d.possessionDate), facing: d.facing || null, pincode: d.pincode || null, videoUrl: d.videoUrl || null,
      metaTitle: d.metaTitle || null, metaDescription: d.metaDescription || null, reraNumber: d.reraNumber || null,
      areaValue: d.areaSqFt, areaUnit: 'SqFt', state: 'Gujarat'
    };
  }

  /** What deleting a property affects — shown in the confirmation dialog. */
  deleteImpact(id: number): Observable<{ openLeads: number; upcomingVisits: number }> { return this.api.get(`/properties/${id}/delete-impact`); }

  /** Soft delete: hidden everywhere, history kept, scheduled visits cancelled. */
  delete(id: number): Observable<{ cancelledVisits: number }> { return this.api.delete(`/properties/${id}`); }

  setStatus(id: number, status: PropertyStatus): Observable<void> { return this.api.patch(`/properties/${id}/status`, { status }); }

  setFlag(id: number, flag: 'isVerified' | 'isFeatured', value: boolean): Observable<void> {
    return flag === 'isVerified'
      ? this.api.patch(`/properties/${id}/verify`, { isVerified: value })
      : this.api.patch(`/properties/${id}/featured`, { isFeatured: value });
  }
}

// ══════════════════════ Admin: leads ══════════════════════

export interface LeadQuery {
  q?: string; status?: LeadStatus | null; source?: LeadSource | null; priority?: LeadPriority | null; agentId?: number | null;
  from?: string | null; to?: string | null; dueOnly?: boolean; propertyId?: number | null; customerId?: number | null; sort?: string; page?: number; pageSize?: number;
}
const leadParams = (q: LeadQuery) => ({
  q: q.q, status: q.status, source: q.source, priority: q.priority, agentId: q.agentId, from: q.from, to: q.to,
  followUpDue: q.dueOnly || null, propertyId: q.propertyId, customerId: q.customerId, sort: q.sort ?? '-createdDate', page: q.page, pageSize: q.pageSize ?? 10
});

@Injectable({ providedIn: 'root' })
export class LeadApi {
  queueEmail(id: number, requestId: string, body: string) {
    return this.api.post<void>(`/leads/${id}/emails`, { requestId, body });
  }
  emailHistory(id: number) {
    return this.api.get<LeadMailStatus[]>(`/leads/${id}/emails`);
  }
  private readonly api = inject(ApiClient);

  list(q: LeadQuery): Observable<PagedResult<LeadItem>> { return this.api.get('/leads', leadParams(q)); }
  /** All matching leads (Kanban board). */
  board(q: LeadQuery): Observable<LeadItem[]> { return this.api.get('/leads/board', { ...leadParams(q), status: null, page: null, pageSize: null }); }
  pipeline(): Observable<PipelineStage[]> { return this.api.get('/leads/pipeline'); }
  get(id: number): Observable<LeadDetail> { return this.api.get(`/leads/${id}`); }

  create(dto: LeadUpsert): Observable<LeadItem> {
    return this.api.post<LeadDetail>('/leads', this.body(dto)).pipe(map(d => d.lead));
  }
  update(id: number, dto: LeadUpsert): Observable<LeadItem> {
    return this.api.put<LeadDetail>(`/leads/${id}`, this.body(dto)).pipe(map(d => d.lead));
  }
  setStatus(id: number, status: LeadStatus, note?: string): Observable<void> { return this.api.patch(`/leads/${id}/status`, { status, note: note || null }); }
  assign(id: number, agentId: number | null): Observable<void> { return this.api.patch(`/leads/${id}/assign`, { agentId }); }
  setPriority(id: number, priority: LeadPriority): Observable<void> { return this.api.patch(`/leads/${id}/priority`, { priority }); }
  addNote(id: number, note: string, activityType = 'Note'): Observable<LeadActivity> { return this.api.post(`/leads/${id}/notes`, { note: note.trim(), activityType }); }
  notes(id: number): Observable<LeadActivity[]> { return this.api.get(`/leads/${id}/notes`); }
  activities(id: number): Observable<LeadActivity[]> { return this.api.get(`/leads/${id}/activities`); }

  convert(id: number, body: { propertyId: number; dealValue: number; commission?: number | null; closedDate?: string | null }): Observable<Deal> {
    return this.api.post(`/leads/${id}/convert`, { ...body, closedDate: iso(body.closedDate) });
  }
  markLost(id: number, reason: string): Observable<void> { return this.api.post(`/leads/${id}/lost`, { reason: reason.trim() }); }
  delete(id: number): Observable<void> { return this.api.delete(`/leads/${id}`); }

  private body(d: LeadUpsert): object {
    return {
      ...d, customerEmail: d.customerEmail || null, nextFollowUpDate: iso(d.nextFollowUpDate),
      requirement: d.requirement?.trim() || null, preferredLocation: d.preferredLocation?.trim() || null, notes: d.notes?.trim() || null
    };
  }
}

// ══════════════════════ Admin: customers ══════════════════════

@Injectable({ providedIn: 'root' })
export class CustomerApi {
  private readonly api = inject(ApiClient);

  list(q: { q?: string; type?: CustomerType | null; source?: LeadSource | null; agentId?: number | null; sort?: string; page?: number; pageSize?: number }): Observable<PagedResult<CustomerItem>> {
    return this.api.get('/customers', { q: q.q, customerType: q.type, source: q.source, agentId: q.agentId, sort: q.sort ?? '-lastActivityDate', page: q.page, pageSize: q.pageSize ?? 10 });
  }
  picker(q?: string): Observable<PickerItem[]> { return this.api.get('/customers/picker', { q }); }
  get(id: number): Observable<CustomerDetail> { return this.api.get(`/customers/${id}`); }
  profile(id: number): Observable<CustomerProfile> { return this.api.get(`/customers/${id}/profile`); }
  create(dto: CustomerUpsert): Observable<CustomerDetail> { return this.api.post('/customers', this.body(dto)); }
  update(id: number, dto: CustomerUpsert): Observable<CustomerDetail> { return this.api.put(`/customers/${id}`, this.body(dto)); }
  delete(id: number): Observable<void> { return this.api.delete(`/customers/${id}`); }

  private body(d: CustomerUpsert): object {
    const types = [...new Set(d.preferredPropertyTypes ?? (d.preferredPropertyType ? [d.preferredPropertyType] : []))];
    return {
      ...d, email: d.email?.trim() || null, alternatePhone: d.alternatePhone?.trim() || null, city: d.city?.trim() || null,
      preferredPropertyTypes: types, preferredPropertyType: types[0] ?? null
    };
  }
}

// ══════════════════════ Admin: site visits ══════════════════════

export interface VisitQuery { q?: string; status?: SiteVisitStatus | null; agentId?: number | null; propertyId?: number | null; customerId?: number | null; from?: string | null; to?: string | null; sort?: string; page?: number; pageSize?: number; }

@Injectable({ providedIn: 'root' })
export class SiteVisitApi {
  private readonly api = inject(ApiClient);

  list(q: VisitQuery): Observable<PagedResult<SiteVisit>> { return this.api.get('/site-visits', { ...q, sort: q.sort ?? 'visitDate', pageSize: q.pageSize ?? 10 }); }
  /** Every visit in a date range (calendar view, max 62 days). */
  range(from: string, to: string, agentId?: number | null): Observable<SiteVisit[]> { return this.api.get('/site-visits/calendar', { from: iso(from), to: iso(to), agentId }); }
  get(id: number): Observable<SiteVisit> { return this.api.get(`/site-visits/${id}`); }
  create(dto: SiteVisitUpsert): Observable<SiteVisit> { return this.api.post('/site-visits', this.body(dto)); }
  update(id: number, dto: SiteVisitUpsert): Observable<SiteVisit> { return this.api.put(`/site-visits/${id}`, this.body(dto)); }
  setStatus(id: number, status: SiteVisitStatus, feedback?: string | null, rating?: number | null): Observable<SiteVisit> {
    return this.api.patch(`/site-visits/${id}/status`, { status, feedback: feedback?.trim() || null, rating: rating ?? null });
  }
  reschedule(id: number, newDate: string, reason?: string | null): Observable<SiteVisit> {
    return this.api.patch(`/site-visits/${id}/reschedule`, { newDate: iso(newDate), reason: reason || null });
  }
  delete(id: number): Observable<void> { return this.api.delete(`/site-visits/${id}`); }

  private body(d: SiteVisitUpsert): object {
    return { ...d, customerId: d.customerId ?? 0, propertyId: d.propertyId ?? 0, visitDate: iso(d.visitDate), notes: d.notes?.trim() || null };
  }
}

// ══════════════════════ Admin: follow-ups ══════════════════════

export type FollowUpBucket = 'today' | 'overdue' | 'upcoming' | 'completed' | 'all';
export interface FollowUpQuery { bucket: FollowUpBucket; type?: FollowUpType | null; priority?: LeadPriority | null; agentId?: number | null; leadId?: number | null; customerId?: number | null; q?: string; page?: number; pageSize?: number; }
type FollowUpInput = Partial<FollowUpUpsert> & Pick<FollowUpUpsert, 'followUpType' | 'dueDate'>;

@Injectable({ providedIn: 'root' })
export class FollowUpApi {
  private readonly api = inject(ApiClient);

  list(q: FollowUpQuery): Observable<PagedResult<FollowUp>> { return this.api.get('/follow-ups', { ...q, pageSize: q.pageSize ?? 20 }); }
  overdue(q: Omit<FollowUpQuery, 'bucket'> = {}): Observable<PagedResult<FollowUp>> { return this.api.get('/follow-ups/overdue', q); }
  summary(): Observable<FollowUpSummary> { return this.api.get('/follow-ups/summary'); }
  withoutNextAction(): Observable<LeadItem[]> { return this.api.get('/follow-ups/leads-without-next-action'); }
  get(id: number): Observable<FollowUp> { return this.api.get(`/follow-ups/${id}`); }
  /** In-app reminder linked to a lead or a customer — nothing is sent by email or SMS. */
  create(dto: FollowUpInput): Observable<FollowUp> { return this.api.post('/follow-ups', this.body(dto)); }
  update(id: number, dto: FollowUpInput): Observable<FollowUp> { return this.api.put(`/follow-ups/${id}`, this.body(dto)); }
  complete(id: number, dto: { outcome: string; nextFollowUpDate?: string | null; nextFollowUpType?: FollowUpType | null; newLeadStatus?: LeadStatus | null }): Observable<FollowUp> {
    return this.api.post(`/follow-ups/${id}/complete`, { ...dto, outcome: dto.outcome?.trim(), nextFollowUpDate: iso(dto.nextFollowUpDate) });
  }
  reschedule(id: number, newDate: string, reason?: string | null): Observable<FollowUp> {
    return this.api.patch(`/follow-ups/${id}/reschedule`, { newDate: iso(newDate), reason: reason || null });
  }
  cancel(id: number): Observable<void> { return this.api.post(`/follow-ups/${id}/cancel`); }

  private body(d: FollowUpInput): object {
    const linkedTo = d.linkedTo ?? (d.leadId ? 'lead' : 'customer');
    return {
      ...d, linkedTo, leadId: linkedTo === 'lead' ? d.leadId ?? null : null, customerId: linkedTo === 'customer' ? d.customerId ?? null : d.customerId ?? null,
      title: d.title?.trim() || null, dueDate: iso(d.dueDate), notes: d.notes?.trim() || null
    };
  }
}

// ══════════════════════ Admin: agents ══════════════════════

export interface AgentImpact { agentId: number; agentName: string; openLeads: number; pendingFollowUps: number; upcomingVisits: number; properties: number; customers: number; hasLogin: boolean; }

@Injectable({ providedIn: 'root' })
export class AgentApi {
  private readonly api = inject(ApiClient);

  list(q: { q?: string; active?: boolean | null; sort?: string } = {}): Observable<AgentItem[]> { return this.api.get('/agents', { ...q, sort: q.sort ?? 'fullName' }); }
  profile(id: number): Observable<AgentProfile> { return this.api.get(`/agents/${id}/profile`); }
  getForEdit(id: number): Observable<AgentUpsert> { return this.api.get(`/agents/${id}`); }

  /** A photo picked in the form arrives as a data URL; it is uploaded as a file after the agent is saved. */
  create(dto: AgentUpsert): Observable<AgentItem> {
    const photo = dto.photoUrl?.startsWith('data:') ? dto.photoUrl : null;
    return this.api.post<AgentItem>('/agents', this.body(dto, photo)).pipe(switchMap(a => this.withPhoto(a, photo)));
  }
  update(id: number, dto: AgentUpsert): Observable<AgentItem> {
    const photo = dto.photoUrl?.startsWith('data:') ? dto.photoUrl : null;
    return this.api.put<AgentItem>(`/agents/${id}`, this.body(dto, photo)).pipe(switchMap(a => this.withPhoto(a, photo)));
  }
  impact(id: number): Observable<AgentImpact> { return this.api.get(`/agents/${id}/impact`); }
  /** Open leads, follow-ups, visits, listings and customers move to `reassignTo` (or become unassigned); the login is disabled. */
  deactivate(id: number, reassignTo: number | null): Observable<AgentItem> { return this.api.post(`/agents/${id}/deactivate`, { reassignTo }); }
  activate(id: number): Observable<AgentItem> { return this.api.post(`/agents/${id}/activate`); }
  /** Soft delete after handing work over. Closed deals keep the agent for reporting. */
  delete(id: number, reassignTo: number | null = null): Observable<void> { return this.api.delete(`/agents/${id}`, { reassignTo }); }

  private body(d: AgentUpsert, photo: string | null): object {
    return { ...d, photoUrl: photo ? null : d.photoUrl || null, whatsApp: d.whatsApp?.trim() || null, loginPassword: d.loginPassword || null };
  }

  private withPhoto(a: AgentItem, photo: string | null): Observable<AgentItem> {
    if (!photo) return of(a);
    const blob = dataUrlToBlob(photo);
    const form = new FormData();
    form.append('file', blob, 'photo' + extensionFor(blob.type));
    return this.api.upload<AgentItem>(`/agents/${a.id}/photo`, form);
  }
}

// ══════════════════════ Admin: dashboard, lookups, pickers ══════════════════════

@Injectable({ providedIn: 'root' })
export class AdminApi {
  private readonly api = inject(ApiClient);

  dashboard(period: DashboardPeriod): Observable<Dashboard> { return this.api.get('/dashboard', { period }); }
  /** Admin activity log, newest first (agents see only entries about their own records). */
  activity(limit = 50): Observable<ActivityLogEntry[]> { return this.api.get('/dashboard/activity', { take: limit }); }
  /** In-app notifications computed by the API (overdue / due-today follow-ups, visits today and tomorrow, new leads). */
  notifications(): Observable<AppNotification[]> { return this.api.get('/dashboard/notifications'); }

  lookups(): Observable<AdminLookups> { return this.api.get('/master/lookups'); }
  localityDetails(): Observable<Locality[]> { return this.api.get('/master/localities'); }
  saveLocality(id: number | null, dto: { name: string; city: string; latitude: number; longitude: number; isActive: boolean }): Observable<Locality> {
    const body = { ...dto, name: dto.name.trim(), city: dto.city.trim() };
    return id ? this.api.put(`/master/localities/${id}`, body) : this.api.post('/master/localities', body);
  }
  saveAmenity(id: number | null, dto: { name: string; icon: string; category: string; isActive: boolean }): Observable<void> {
    const body = { ...dto, name: dto.name.trim() };
    return (id ? this.api.put(`/master/amenities/${id}`, body) : this.api.post('/master/amenities', body)).pipe(map(() => undefined));
  }
  allAmenities(): Observable<Amenity[]> { return this.api.get('/master/amenities'); }
  propertyPicker(): Observable<PickerItem[]> { return this.api.get('/master/property-picker'); }
  leadPicker(customerId?: number | null): Observable<PickerItem[]> { return this.api.get('/master/lead-picker', { customerId }); }
}
