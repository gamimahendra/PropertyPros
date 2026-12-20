import { HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ReportDefinition, ReportResult } from '../models/models';
import { ApiClient, NO_REFRESH } from './api.service';

export interface ReportQuery { from?: string | null; to?: string | null; agentId?: number | null; }

/** Reports aggregated by the API from SQL Server (agents see only their own data; reports require Admin or Sales). */
@Injectable({ providedIn: 'root' })
export class ReportService {
  private readonly api = inject(ApiClient);

  readonly definitions: ReportDefinition[] = [
    { key: 'inventory-status', title: 'Inventory by Status', description: 'Available, under offer, sold, rented, draft and inactive listings', icon: 'pie', usesDates: false },
    { key: 'inventory-type', title: 'Properties by Type', description: 'Listings per property type, split by sale and rent', icon: 'building', usesDates: false },
    { key: 'sale-vs-rent', title: 'Sale vs Rental', description: 'Supply, closed deals and values for sale and rental listings', icon: 'compare', usesDates: true },
    { key: 'property-inventory', title: 'Property Inventory', description: 'All listings with price, status, views and enquiries', icon: 'list', usesDates: false },
    { key: 'lead-pipeline', title: 'Leads by Status', description: 'Leads by stage and stage-to-stage share', icon: 'funnel', usesDates: true },
    { key: 'conversion-summary', title: 'Lead Conversion Summary', description: 'Open, converted and lost leads with conversion and win rates', icon: 'trending-up', usesDates: true },
    { key: 'lead-sources', title: 'Lead Sources', description: 'Where leads come from and how well they convert', icon: 'target', usesDates: true },
    { key: 'monthly-enquiries', title: 'Monthly Enquiry Trends', description: 'New enquiries and conversions per month', icon: 'chart', usesDates: true },
    { key: 'visit-status', title: 'Site Visits by Status', description: 'Scheduled, confirmed, completed, cancelled and no-show visits', icon: 'calendar', usesDates: true },
    { key: 'site-visits', title: 'Site Visits', description: 'Every visit with status, rating and feedback', icon: 'calendar-check', usesDates: true },
    { key: 'follow-ups', title: 'Follow-ups', description: 'Calls, WhatsApp, emails and meetings', icon: 'phone', usesDates: true },
    { key: 'agent-performance', title: 'Agent Performance', description: 'Leads, visits, conversions and sales by agent', icon: 'award', usesDates: true },
    { key: 'sales', title: 'Sales & Rentals', description: 'Closed deals with value and commission', icon: 'rupee', usesDates: true },
    { key: 'location-inventory', title: 'Location Summary', description: 'Supply and average prices by locality', icon: 'map-pin', usesDates: false }
  ];

  run(key: string, q: ReportQuery): Observable<ReportResult> {
    return this.api.get(`/reports/${encodeURIComponent(key)}`, { from: q.from ? new Date(q.from).toISOString() : null, to: q.to ? new Date(q.to).toISOString() : null, agentId: q.agentId });
  }

  /** Records a browser-side export (Excel / PDF / print) in the server audit log. Failures are ignored. */
  logExport(key: string, format: string): void {
    this.api.post(`/reports/${encodeURIComponent(key)}/exported?format=${encodeURIComponent(format)}`, {}, new HttpContext().set(NO_REFRESH, true)).subscribe({ error: () => undefined });
  }
}
