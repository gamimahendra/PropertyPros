// View models returned by the data services (core/services/data.services.ts). Shaped like typical API DTOs so a real backend can be plugged in later.

export type PropertyType = 'Apartment' | 'Villa' | 'IndependentHouse' | 'Penthouse' | 'Plot' | 'Office' | 'Shop' | 'Warehouse';
export type PropertyPurpose = 'Sale' | 'Rent';
export type FurnishingType = 'Unfurnished' | 'SemiFurnished' | 'FullyFurnished';
export type PossessionStatus = 'ReadyToMove' | 'UnderConstruction';
/** Listing status (stored as these exact strings in SQL Server). Available and Under Offer listings are visible on the public website. */
export type PropertyStatus = 'Draft' | 'Available' | 'UnderOffer' | 'Sold' | 'Rented' | 'Inactive';
export type MediaType = 'Image' | 'Video' | 'FloorPlan';
export type CustomerType = 'Buyer' | 'Seller' | 'Tenant' | 'Landlord' | 'Investor';
export type LeadStatus = 'New' | 'Contacted' | 'Interested' | 'SiteVisit' | 'Negotiation' | 'Converted' | 'Lost';
export type LeadSource = 'Website' | 'WhatsApp' | 'Direct' | 'Google' | 'Facebook' | 'Referral' | 'PropertyPortal' | 'Other';
export type LeadPriority = 'Low' | 'Medium' | 'High' | 'Hot';
export type SiteVisitStatus = 'Scheduled' | 'Confirmed' | 'Completed' | 'Cancelled' | 'NoShow';
export type FollowUpType = 'Call' | 'WhatsApp' | 'Email' | 'Meeting';
export type FollowUpStatus = 'Pending' | 'Completed' | 'Cancelled';
export type NearbyCategory = 'School' | 'Hospital' | 'Metro' | 'Mall';
export type RoleName = 'Admin' | 'Agent' | 'Sales' | 'Customer';

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface PropertyCard {
  id: number;
  slug: string;
  propertyCode: string;
  title: string;
  propertyType: PropertyType;
  purpose: PropertyPurpose;
  price: number;
  areaSqFt: number;
  bhk: number | null;
  bathrooms: number | null;
  parking: number | null;
  furnishing: FurnishingType | null;
  possession: PossessionStatus;
  locality: string;
  city: string;
  latitude: number;
  longitude: number;
  coverImageUrl: string | null;
  imageCount: number;
  status: PropertyStatus;
  isVerified: boolean;
  isFeatured: boolean;
  isProject: boolean;
  agentId: number | null;
  agentName: string | null;
  agentPhone: string | null;
  agentWhatsApp: string | null;
  createdDate: string;
}

export interface Media { id: number; mediaType: MediaType; url: string; caption: string | null; sortOrder: number; isCover: boolean; }
export interface Amenity { id: number; name: string; icon: string; category: string; isActive: boolean; }
export interface NearbyPlace { id: number; name: string; category: NearbyCategory; latitude: number; longitude: number; distanceKm: number; }

export interface AgentCard {
  id: number;
  fullName: string;
  designation: string;
  phone: string;
  whatsApp: string | null;
  email: string;
  photoUrl: string | null;
  experienceYears: number;
  languages: string | null;
  specialization: string | null;
  activeListings: number;
  dealsClosed: number;
}

export interface PropertyDetail {
  id: number;
  propertyCode: string;
  title: string;
  slug: string;
  propertyType: PropertyType;
  purpose: PropertyPurpose;
  price: number;
  maintenanceCharges: number | null;
  priceNegotiable: boolean;
  areaSqFt: number;
  carpetAreaSqFt: number | null;
  bhk: number | null;
  bathrooms: number | null;
  balconies: number | null;
  floor: number | null;
  totalFloors: number | null;
  parking: number | null;
  furnishing: FurnishingType | null;
  possession: PossessionStatus;
  possessionDate: string | null;
  yearBuilt: number | null;
  facing: string | null;
  isProject: boolean;
  projectName: string | null;
  developerName: string | null;
  reraNumber: string | null;
  localityId: number;
  locality: string;
  address: string;
  city: string;
  pincode: string | null;
  latitude: number;
  longitude: number;
  description: string;
  videoUrl: string | null;
  metaTitle: string | null;
  metaDescription: string | null;
  status: PropertyStatus;
  isVerified: boolean;
  isFeatured: boolean;
  publishedDate: string | null;
  createdDate: string;
  modifiedDate: string | null;
  viewCount: number;
  enquiryCount: number;
  agentId: number | null;
  agent: AgentCard | null;
  media: Media[];
  amenities: Amenity[];
  nearbyPlaces: NearbyPlace[];
}

export interface PropertySearchQuery {
  q?: string;
  purpose?: PropertyPurpose | null;
  category?: 'residential' | 'commercial' | null;
  types?: PropertyType[];
  localityIds?: number[];
  location?: string;
  minPrice?: number | null;
  maxPrice?: number | null;
  bhk?: number[];
  minArea?: number | null;
  maxArea?: number | null;
  furnishing?: FurnishingType[];
  amenityIds?: number[];
  possession?: PossessionStatus | null;
  verified?: boolean | null;
  featured?: boolean | null;
  isProject?: boolean | null;
  north?: number; south?: number; east?: number; west?: number;
  ids?: number[];
  status?: PropertyStatus | null;
  agentId?: number | null;
  sort?: string;
  page?: number;
  pageSize?: number;
}

export interface PropertyUpsert {
  title: string;
  propertyType: PropertyType;
  purpose: PropertyPurpose;
  price: number | null;
  maintenanceCharges: number | null;
  priceNegotiable: boolean;
  areaSqFt: number | null;
  carpetAreaSqFt: number | null;
  bhk: number | null;
  bathrooms: number | null;
  balconies: number | null;
  floor: number | null;
  totalFloors: number | null;
  parking: number | null;
  furnishing: FurnishingType | null;
  possession: PossessionStatus;
  possessionDate: Date | string | null;
  yearBuilt: number | null;
  facing: string | null;
  isProject: boolean;
  projectName: string | null;
  developerName: string | null;
  reraNumber: string | null;
  localityId: number | null;
  address: string;
  city: string;
  pincode: string | null;
  latitude: number;
  longitude: number;
  description: string;
  videoUrl: string | null;
  metaTitle: string | null;
  metaDescription: string | null;
  agentId: number | null;
  status: PropertyStatus;
  isVerified: boolean;
  isFeatured: boolean;
  amenityIds: number[];
  /** Full media list (images + floor plans) — images may be data URLs picked from the user's device. */
  media: Media[];
}

export interface LookupItem { id: number; name: string; count: number; }
export interface PublicLookups {
  localities: LookupItem[];
  amenities: Amenity[];
  typeCounts: { key: PropertyType; value: number }[];
  maxSalePrice: number;
  maxRentPrice: number;
}
export interface SiteStats { happyClients: number; propertiesListed: number; verifiedAgents: number; projects: number; localities: number; }
export interface PublicSubmitResult { reference: string; message: string; }

// ── CRM ──
export interface LeadItem {
  id: number;
  leadCode: string;
  customerId: number;
  customerName: string;
  customerPhone: string;
  customerEmail: string | null;
  propertyId: number | null;
  propertyTitle: string | null;
  propertySlug: string | null;
  requirement: string | null;
  purpose: PropertyPurpose | null;
  budgetMin: number | null;
  budgetMax: number | null;
  preferredLocation: string | null;
  propertyType: PropertyType | null;
  bhk: number | null;
  source: LeadSource;
  assignedAgentId: number | null;
  assignedAgentName: string | null;
  status: LeadStatus;
  priority: LeadPriority;
  nextFollowUpDate: string | null;
  /** Latest call / WhatsApp / email / meeting / status change recorded on the lead. */
  lastContactDate: string | null;
  notes: string | null;
  createdDate: string;
  modifiedDate: string | null;
}
export interface LeadActivity { id: number; activityType: string; description: string; createdBy: string | null; createdDate: string; }
export interface Deal { id: number; leadId: number; propertyId: number; propertyTitle: string; customerId: number; customerName: string; agentId: number | null; agentName: string | null; dealType: PropertyPurpose; dealValue: number; commission: number | null; closedDate: string; }
export interface LeadDetail { lead: LeadItem; lostReason: string | null; convertedDate: string | null; activities: LeadActivity[]; followUps: FollowUp[]; siteVisits: SiteVisit[]; deal: Deal | null; }
export interface PipelineStage { status: LeadStatus; count: number; value: number; }
export interface LeadUpsert {
  customerId: number | null;
  customerName?: string | null;
  customerPhone?: string | null;
  customerEmail?: string | null;
  propertyId: number | null;
  requirement: string | null;
  purpose: PropertyPurpose | null;
  budgetMin: number | null;
  budgetMax: number | null;
  preferredLocation: string | null;
  propertyType: PropertyType | null;
  bhk: number | null;
  source: LeadSource;
  assignedAgentId: number | null;
  status: LeadStatus;
  priority: LeadPriority;
  nextFollowUpDate: Date | string | null;
  notes: string | null;
}

export interface CustomerItem {
  id: number; fullName: string; phone: string; email: string | null; customerType: CustomerType; city: string | null;
  requirement: string | null; budgetMin: number | null; budgetMax: number | null; preferredLocation: string | null; preferredPropertyTypes: PropertyType[]; source: LeadSource;
  assignedAgentId: number | null; assignedAgentName: string | null; enquiryCount: number; lastActivityDate: string | null; createdDate: string;
}
export interface CustomerDetail {
  id: number; fullName: string; phone: string; alternatePhone: string | null; email: string | null; customerType: CustomerType; city: string | null;
  requirement: string | null; budgetMin: number | null; budgetMax: number | null; preferredLocation: string | null; preferredPropertyType: PropertyType | null;
  /** All property types the customer is interested in (the first one is mirrored in preferredPropertyType). */
  preferredPropertyTypes: PropertyType[];
  preferredBhk: number | null; source: LeadSource; notes: string | null; assignedAgentId: number | null; assignedAgentName: string | null;
  createdDate: string; lastActivityDate: string | null;
}
export interface CustomerActivity { date: string; type: string; title: string; description: string | null; by: string | null; }
export interface CustomerProfile {
  customer: CustomerDetail; interestedProperties: PropertyCard[]; enquiries: LeadItem[]; siteVisits: SiteVisit[]; followUps: FollowUp[]; activity: CustomerActivity[];
}
export type CustomerUpsert = Omit<CustomerDetail, 'id' | 'assignedAgentName' | 'createdDate' | 'lastActivityDate'>;

export interface SiteVisit {
  id: number; customerId: number; customerName: string; customerPhone: string; propertyId: number; propertyTitle: string; propertyLocality: string | null;
  propertySlug: string | null; leadId: number | null; agentId: number | null; agentName: string | null; visitDate: string; durationMinutes: number;
  status: SiteVisitStatus; notes: string | null; feedback: string | null; rating: number | null; createdDate: string;
}
export interface SiteVisitUpsert { customerId: number | null; propertyId: number | null; leadId: number | null; agentId: number | null; visitDate: Date | string | null; durationMinutes: number; status: SiteVisitStatus; notes: string | null; }

export type FollowUpLink = 'lead' | 'customer';
export interface FollowUp {
  id: number; title: string; priority: LeadPriority; linkedTo: FollowUpLink; leadId: number | null; leadCode: string | null; leadStatus: LeadStatus | null; customerId: number; customerName: string; customerPhone: string;
  customerEmail: string | null; propertyTitle: string | null; assignedAgentId: number | null; assignedAgentName: string | null; followUpType: FollowUpType;
  dueDate: string; status: FollowUpStatus; notes: string | null; outcome: string | null; completedDate: string | null; isOverdue: boolean;
}
export interface FollowUpUpsert {
  title: string; linkedTo: FollowUpLink; leadId: number | null; customerId: number | null; followUpType: FollowUpType; priority: LeadPriority;
  dueDate: string; assignedAgentId: number | null; notes: string | null;
}
export interface FollowUpSummary { today: number; overdue: number; upcoming: number; completedThisWeek: number; leadsWithoutNextAction: number; }

export interface AgentItem {
  id: number; fullName: string; designation: string; phone: string; whatsApp: string | null; email: string; photoUrl: string | null; isActive: boolean;
  experienceYears: number; specialization: string | null; assignedProperties: number; assignedLeads: number; siteVisits: number; conversions: number;
  salesValue: number; hasLogin: boolean;
}
export interface AgentUpsert {
  fullName: string; designation: string; phone: string; whatsApp: string | null; email: string; photoUrl: string | null; bio: string | null;
  experienceYears: number; languages: string | null; specialization: string | null; reraNumber: string | null; monthlyTarget: number | null;
  isActive: boolean; loginPassword?: string | null;
}
export interface MonthlyValue { month: string; count: number; value: number; }
export interface AgentProfile {
  agent: AgentItem; bio: string | null; languages: string | null; reraNumber: string | null; monthlyTarget: number | null; conversionRate: number;
  properties: PropertyCard[]; recentLeads: LeadItem[]; upcomingVisits: SiteVisit[]; monthlySales: MonthlyValue[]; pipeline: PipelineStage[];
}

// ── Admin ──
export interface CurrentUser { id: number; fullName: string; email: string; role: RoleName; agentId: number | null; phone: string | null; }
export interface Kpi { key: string; label: string; value: number; changePercent: number | null; format: 'number' | 'currency' | 'percent'; icon: string; tone: string; link: string | null; query?: Record<string, string>; }
export interface ChartPoint { label: string; value: number; }
export type DashboardPeriod = 'today' | 'week' | 'month' | 'quarter' | 'year';
export type ActivityEntity = 'property' | 'lead' | 'customer' | 'visit' | 'followUp' | 'agent' | 'settings';
export interface ActivityLogEntry { id: number; date: string; entity: ActivityEntity; entityId: number | null; action: string; text: string; by: string | null; link: string | null; }
export interface ConversionSummary { total: number; open: number; converted: number; lost: number; conversionRate: number; winRate: number; avgDaysToConvert: number | null; dealValue: number; }
export interface DashboardSummary { kpis: Kpi[]; conversion: ConversionSummary; }
export interface AppNotification { id: string; tone: 'red' | 'orange' | 'blue' | 'green'; icon: string; title: string; text: string; date: string; link: string; query?: Record<string, string>; }
export interface Dashboard {
  periodLabel: string;
  conversion: ConversionSummary;
  recentActivity: ActivityLogEntry[];
  kpis: Kpi[];
  leadsTrend: { label: string; leads: number; converted: number }[];
  propertyStatus: ChartPoint[];
  leadSources: ChartPoint[];
  pipeline: PipelineStage[];
  recentLeads: LeadItem[];
  recentProperties: PropertyCard[];
  upcomingVisits: SiteVisit[];
  todaysFollowUps: FollowUp[];
  overdueFollowUps: FollowUp[];
}
export interface ReportColumn { field: string; caption: string; dataType: 'string' | 'number' | 'date' | 'datetime'; format: 'currency' | 'percent' | null; }
export interface ReportResult { key: string; title: string; subtitle: string | null; columns: ReportColumn[]; rows: Record<string, string | number | null>[]; summary: { label: string; value: string }[]; }
export interface ReportDefinition { key: string; title: string; description: string; icon: string; usesDates: boolean; }
export interface Locality { id: number; name: string; city: string; latitude: number; longitude: number; isActive: boolean; propertyCount: number; }
export interface AdminLookups { agents: LookupItem[]; localities: LookupItem[]; amenities: Amenity[]; }
export interface PickerItem { id: number; name: string; subtitle: string | null; }
