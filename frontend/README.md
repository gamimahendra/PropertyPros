# PropertyPro — Angular frontend (free & open-source)

A real estate website and admin CRM built with **Angular 21** and no paid UI libraries.
Since Phase 4, all data comes from the **PropertyPro ASP.NET Core Web API** and is stored in **SQL Server** (`PropertyProDB`).

## Run locally

1. Set up the database and start the API — see `../Database/README.md` and `../backend/README.md`.
2. Start the frontend:

```bash
npm install
npm start            # http://localhost:4200  (talks to the API at http://localhost:5080/api)
npm run build        # production build → dist/frontend/browser
```

Requirements: Node.js 20.19+ or 22.12+. The API URL is the only setting: `src/environments/environment.development.ts`
(`apiUrl: 'http://localhost:5080/api'`) and `environment.ts` for production (`'/api'`, i.e. the API served on the same site).
**No database credentials or secrets live in the frontend** — the browser only keeps the signed-in user's JWT.

## Phase 4 — SQL Server + Web API integration (this delivery)

| Area | How it works now |
|---|---|
| Data services | `core/services/data.services.ts` keeps the same classes and methods (PublicApi, PropertyApi, LeadApi, CustomerApi, SiteVisitApi, FollowUpApi, AgentApi, AdminApi), now implemented with `HttpClient` against the API. Screens did not change. |
| HTTP plumbing | `core/services/api.service.ts` (`ApiClient`, query builder, `DataChanges` refresh signal, data-URL → file helpers) and `core/services/api.interceptor.ts` (adds the JWT to API calls only, signs out on 401, turns `/api/files/...` into full URLs, refreshes open screens after saves). |
| Sign-in | `core/services/auth.service.ts` → `POST /api/auth/login`, `/register`, `/me`, `/profile`, `/change-password`. Passwords are checked on the server; the browser stores only the token (`localStorage` key `pp.auth`). Role checks in the UI are cosmetic — the API enforces every permission. |
| Photos | The property form still resizes images in the browser, then uploads them as files (`POST /api/properties/{id}/media`), and saves captions, order and the cover with `PUT /api/properties/{id}/media/sync`. A listing that should go live is saved as Draft first, its photos are uploaded, then it is published. Agent photos use `POST /api/agents/{id}/photo`. |
| Reports | `core/services/report.service.ts` → `GET /api/reports/{key}` (aggregated in SQL Server). CSV / print exports are logged on the server. |
| Settings | `core/services/settings.service.ts` → `GET/PUT/DELETE /api/settings` (stored in `AppSettings`). The last copy is cached so the site renders if the API is briefly down. |
| Favourites | Signed-in users: `/api/favorites` (table `PropertyFavorites`); favourites saved before signing in are merged on sign-in. |
| Errors | `core/utils/errors.ts` reads RFC 7807 problem details: field errors are shown next to form fields, and network / 403 / 404 / 409 / 429 / 500 responses get friendly messages. |

### Accounts
There are **no built-in demo accounts or default passwords**. The first administrator is created by the API from
user-secrets (see `../backend/README.md`). The administrator then adds agents (with an optional sign-in password)
from **Admin → Agents**. Website visitors can register a Customer account on `/register`.

## Phase 3 — admin dashboard & management

Sign in at `/login`, then open `/admin`. Every admin screen reads and writes the same database as the public site,
so a change in one place (e.g. deleting a property, completing a follow-up) is reflected on the dashboard, in reports and on the website.

| Route | Screen |
|---|---|
| `/admin/dashboard` | 8 KPIs (total / available / sold / rented properties, total & new leads, scheduled visits, converted leads), quick actions, property status donut, monthly enquiries chart, lead sources, pipeline, lead conversion summary, latest enquiries, upcoming visits, recently added properties, today's & overdue follow-ups, recent activity |
| `/admin/properties` | List with image, title, ID, location, type, sale/rent price, BHK, area, status, featured toggle, created date; search (title / ID / location), filters (type, Buy / Rent / Commercial, min–max price, featured, agent), status tabs, sort (newest, oldest, price, title), pagination, clear filters, empty state; view / edit / status / verify / delete with confirmation |
| `/admin/properties/new`, `/admin/properties/:id/edit` | Add / edit form: listing purpose Buy / Rent / Commercial (commercial sale or lease), type, sale price or monthly rent, area with unit (sq.ft / sq.m / sq.yd, stored as sq.ft), BHK, bathrooms, balconies, furnishing, location, amenities, status, featured, agent, photos (add / replace / reorder / cover) and floor plans, validation |
| `/admin/properties/:id` | Property view |
| `/admin/leads`, `/admin/leads/:id` | Table + pipeline board; email, interested property, source, agent, status, priority, last contact, next follow-up; change status / priority / agent from the row menu; notes & activity history; convert / lost; delete |
| `/admin/customers`, `/admin/customers/:id` | Search name / phone / email; type tabs; add / edit / view / delete; budget range, preferred locations, several interested property types; linked leads, visits, follow-ups |
| `/admin/site-visits` | List (upcoming / today / past / all / date range) and month calendar; schedule, edit / reschedule, complete, cancel, no-show; agent clash check |
| `/admin/follow-ups` | Title, linked lead **or** customer, agent, due date & time, priority, type, notes; add, edit, complete (with next step), reschedule, cancel; today / overdue / upcoming / completed tabs, overdue markers, priority filter |
| `/admin/agents`, `/admin/agents/:id` | Active / inactive / all, search, sort; add / edit / view; **deactivate or delete with hand-over** of open leads, follow-ups, visits, listings and customers to another agent (or unassigned) — the login is disabled |
| `/admin/reports` | 14 reports incl. inventory by status, properties by type, sale vs rental, leads by status, conversion summary, lead sources, monthly enquiry trends, visits by status, agent performance; date range, agent filter, search, sort, CSV export, print / save as PDF; aggregated by the API |
| `/admin/settings` | Company name / contacts / address / logo (preview, stored in SQL Server), currency display (Lakh-Crore or full amount), default area unit, theme (marked unavailable), profile link, localities, amenities, API / database status |
| `/admin/anything-else` | Admin "page not found" inside the admin layout |

Header: page title + breadcrumbs, global search, **notifications panel** (overdue / due-today follow-ups, today's and tomorrow's visits, new leads; mark as read — in-app only, nothing is emailed or pushed), user menu, sidebar collapse, mobile bottom nav.
Sidebar: Dashboard, Properties, Add Property, Leads, Customers, Site Visits, Follow-ups, Agents, Reports, Settings, Back to Website, Logout.

Property statuses: **Draft, Available, Under Offer, Sold, Rented, Inactive** (same badge colours in admin and on the website). Available and Under Offer listings are public.

Key Phase 3 files: `core/services/settings.service.ts` (new), `core/services/data.services.ts`, `core/services/report.service.ts`, `core/data/demo-store.service.ts`
(migrates Phase 2 data in place and adds the activity log), `core/models/models.ts`, `layout/admin-layout.component.*`, `shared/components/brand.component.ts` (new),
`features/admin/admin-not-found.component.ts` (new), `features/admin/shared/agent-handover-dialog.component.ts` (new), and the screens under `features/admin/*`.

Browser storage keys (Phase 4): `pp.auth` (JWT + profile), `pp.settings.cache`, `pp.favourites` (signed-out visitors), `pp.compare`, `pp.notifications.read`, `pp.sidebar`.

## Phase 2 — public website

| Route | Page |
|---|---|
| `/` | Home: Buy / Rent / Commercial search, featured, recently added, popular locations, Buy vs Rent, why choose us, featured agents, owner CTA |
| `/properties` | Search: filters (Buy/Rent/Commercial, location, min–max price, type, BHK, minimum area, furnishing, availability, amenities), text search (title, location, description), sort (newest, price ↑/↓, popularity), pagination, grid/list/map, mobile filter drawer — all synced to the URL |
| `/properties?purpose=Sale` · `?purpose=Rent` · `?category=commercial` | Buy, Rent and Commercial menu items |
| `/properties/:id` | Property details: gallery, specs, ref ID, listing date, amenities, floor plan, OSM map, agent, inline enquiry form (saved locally), EMI calculator, similar properties, favourite/compare, "Back to search results" with the same filters, not-found state |
| `/property/:slug` | Old SEO link — same details page |

Key Phase 2 files: `layout/site-header.component.*`, `layout/site-footer.component.*`, `shared/components/property-card.component.*`,
`shared/components/property-filter.component.*`, `shared/components/property-enquiry.component.ts`, `features/public/home/*`,
`features/public/properties/*`, `features/public/property-details/*`, `core/services/ui.services.ts` (FavouritesService, CompareService, SearchMemoryService),
`core/services/data.services.ts` (PublicApi = the property service).

### Obsolete files you can delete (after you approve)
- From the DevExtreme version (one-line stubs): `core/interceptors/http.interceptors.ts`, `features/admin/agents/agent-form-dialog.component.ts`,
  `features/admin/audit-log/`, `features/admin/documents/`, `features/admin/master-data/`, `features/admin/users/`,
  `features/admin/properties/property-assets.component.*`, `features/admin/site-visits/business-day.ts`, `styles/_devextreme.scss`, `proxy.conf.json`.
  (`core/services/api.service.ts` is **in use again** since Phase 4.)
- From the browser-only demo (Phase 1–3), no longer imported by any screen: `core/data/demo-store.service.ts`, `core/data/projections.ts`,
  `core/data/db.types.ts`, `core/data/seed-data.ts` (its records are the source of `Database/PropertyPro_SeedData.sql`), `core/utils/sha256.ts`.

## What's included

**Public site:** Home (Buy / Rent / Sell search tabs, featured, latest, popular locations, why-us, agents, contact), property listing (grid / list / map views, filters, sorting by price / newest / popularity, pagination, favourite and compare), property details (gallery, specs, amenities, floor plan, OpenStreetMap location and nearby places, agent card, enquiry / visit request, EMI calculator, similar properties), agents (search, language and specialisation filters, sorting), about, services, contact, list your property, compare (up to 3), favourites, smart property finder, EMI calculator page, map search, login and register.

**Admin** (separate layout with sidebar, top bar, breadcrumbs and mobile bottom nav): dashboard (8 KPI cards with a period filter, SVG charts, pipeline, recent enquiries and properties, upcoming visits, today's and overdue follow-ups), properties (list, add, edit, view and delete; status and verify / feature; photo upload with in-browser resize, cover, captions and drag-to-reorder; floor plans; map pin; SEO preview), leads (table and drag-and-drop pipeline board; convert / lost; detail page with timeline), customers (list and profile), site visits (list and month calendar with clash detection; confirm, complete with rating, reschedule, cancel), follow-ups (today / overdue / upcoming / completed; call, WhatsApp, email, meeting, reschedule, complete), agents (list, profile and add / edit), reports (8 reports with date and agent filters, search, sort, paging, CSV export and print / save as PDF), my profile (details and password) and settings (localities, amenities, storage use, JSON backup, reset).

## Architecture

```
src/app/
  core/
    services/    data.services.ts (PublicApi, PropertyApi, LeadApi, CustomerApi, SiteVisitApi, FollowUpApi, AgentApi, AdminApi — HttpClient),
                 api.service.ts + api.interceptor.ts (HTTP plumbing), report.service.ts, settings.service.ts,
                 auth.service.ts (JWT sign-in + UI role permissions), ui.services.ts (toasts, confirm, SEO, favourites, compare)
    data/        obsolete browser-demo store (not imported any more)
    models/      typed view models        guards/  auth / permission / guest guards
    utils/       format, validators (Reactive Forms), search-params, sha256, download/CSV, errors
  shared/components/   property card, gallery, filters, map (Leaflet), EMI calculator, enquiry dialog, modal/toast/confirm,
                       searchable picker (ControlValueAccessor), SVG charts, sortable headers, table footer, image resize
  layout/        public and admin layouts
  features/      public/*, auth/*, admin/* (all lazy-loaded routes)
src/styles/      design tokens, base, components, forms, overlays, admin
```

The services return Observables backed by the Web API; screens never call HttpClient directly.

## Dependencies and licences

| Package | Licence | Why |
|---|---|---|
| @angular/* | MIT | Framework, Router, Reactive Forms |
| rxjs | Apache-2.0 | Angular dependency |
| tslib | 0BSD | Angular dependency |
| leaflet | BSD-2-Clause | Free map library (lazy-loaded only on map pages) |
| Inter, Plus Jakarta Sans font files in `public/fonts` | OFL-1.1 | Self-hosted fonts (no Google Fonts request, no npm package) |
| @types/leaflet, typescript, prettier, @angular/cli, @angular/build | MIT / Apache-2.0 | Development only |

Phases 3 and 4 added **no packages**: package.json and package-lock.json are unchanged (HttpClient is part of `@angular/common`). All admin UI (tables, menus, modals, tabs, pagination, charts, icons) is native Angular, HTML, SCSS and inline SVG.
`leaflet` was already in the project's original package.json and is only used by the public map views.

Removed: `devextreme`, `devextreme-angular` (commercial licence), `exceljs` and `jspdf`. They may still sit in `node_modules` until your next `npm install`; nothing imports them. They were replaced by native CSV export and the browser's print / save-as-PDF. Icons and charts are local SVG, and tables, modals, the calendar and the kanban board are plain Angular code.

## External services (free, but with usage policies)

- **OpenStreetMap tiles** (`tile.openstreetmap.org`): donation-funded and rate-limited. They're fine for development and demos. For production traffic, point `environment.map.tileUrl` at your own tile server or a provider whose terms allow it, and keep the attribution. If the tiles can't load, the map still shows markers.
- **Demo photos** are hot-linked from `images.unsplash.com` (Unsplash License, free to use). When they can't load, a local placeholder is shown. For production, host your own images.
- **WhatsApp, call and email buttons** only open `wa.me`, `tel:` and `mailto:` links. They don't send anything themselves.

## Limitations

- **Notifications are in-app only.** The bell and dashboard reminders come from the API; no email, SMS or push notification is sent. Forms create CRM records only.
- **Map tiles and sample photos** come from free public services (OpenStreetMap, Unsplash) with usage policies — host your own for production.
- **Sessions** last for the JWT lifetime (`Jwt:ExpiryMinutes`, default 8 h); there is no refresh token, so users sign in again after it expires.
- Dark theme is not available yet.
