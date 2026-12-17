import { Injectable, signal } from '@angular/core';
import { PropertyCard, PropertyDetail } from '../../core/models/models';

export type EnquiryMode = 'enquiry' | 'visit' | 'callback';
export type EnquiryTarget = Pick<PropertyCard, 'id' | 'title' | 'locality' | 'price' | 'purpose' | 'coverImageUrl' | 'propertyCode'> | null;

/** Opens the single, app-wide enquiry / schedule-visit dialog from anywhere (cards, details, agents…). */
@Injectable({ providedIn: 'root' })
export class EnquiryDialogService {
  readonly state = signal<{ open: boolean; mode: EnquiryMode; property: EnquiryTarget; agentName?: string | null }>({ open: false, mode: 'enquiry', property: null });

  open(mode: EnquiryMode, property: PropertyCard | PropertyDetail | null = null, agentName?: string | null): void {
    const target: EnquiryTarget = property
      ? {
          id: property.id, title: property.title, locality: property.locality, price: property.price, purpose: property.purpose,
          propertyCode: property.propertyCode,
          coverImageUrl: 'coverImageUrl' in property ? property.coverImageUrl : (property.media.find(m => m.isCover)?.url ?? property.media[0]?.url ?? null)
        }
      : null;
    this.state.set({ open: true, mode, property: target, agentName });
  }

  close(): void {
    this.state.update(s => ({ ...s, open: false }));
  }
}
