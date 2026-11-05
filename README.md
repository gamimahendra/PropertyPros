# PropertyPro — ASP.NET Core Web API (.NET 10, EF Core 10, SQL Server)

Clean-architecture solution `PropertyPro.slnx`:

| Project | Contents |
|---|---|
| `PropertyPro.Domain` | Entities and enums (`Property`, `Lead`, `Customer`, `SiteVisit`, `FollowUp`, `Agent`, `User`, …) |
| `PropertyPro.Application` | DTOs with validation, services (business rules, agent data scoping, audit), interfaces |
| `PropertyPro.Infrastructure` | `AppDbContext` + EF Core mappings to the SQL scripts' table and column names, password hashing (PBKDF2), JWT, local file storage, start-up bootstrapper |
| `PropertyPro.Api` | Controllers, JWT auth + role policies, ProblemDetails error handling, CORS, rate limiting, OpenAPI (Development) |

Packages (all free, MIT): `Microsoft.EntityFrameworkCore.SqlServer` 10.0.0, `Microsoft.EntityFrameworkCore.Design` 10.0.0,
`Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.0, `Microsoft.AspNetCore.OpenApi` 10.0.0, `Microsoft.IdentityModel.JsonWebTokens` 8.14.0.
Phase 4 added no packages.

## 1. Create the database

Run `Database/PropertyPro_CompleteSetup.sql` in SSMS on `.\SQLEXPRESS` (steps in `Database/README.md`).
**The API does not create or migrate tables** — the SQL scripts are the single source of the schema. On start-up it only checks
the connection, makes sure the four roles exist and (optionally) creates the first administrator.

## 2. Configure the API (once)

The connection string in `src/PropertyPro.Api/appsettings.json` uses Windows authentication, so it contains no password:

```
Server=.\SQLEXPRESS;Database=PropertyProDB;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True
```

Secrets go into **User Secrets** (stored outside the repository, in your Windows profile). From `backend`:

```powershell
cd src\PropertyPro.Api
# JWT signing key: a random string of 48+ characters. PowerShell 7 can generate one:
dotnet user-secrets set "Jwt:Key" "$([Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48)))"
# (Windows PowerShell 5.1: paste any long random string you generate with a password manager instead.)

# First administrator — created on the next start only if no active admin exists:
dotnet user-secrets set "Bootstrap:AdminName"     "Your Name"
dotnet user-secrets set "Bootstrap:AdminEmail"    "you@yourcompany.in"
dotnet user-secrets set "Bootstrap:AdminPassword" "<choose a strong password>"   # 10+ chars, upper, lower, digit
```

Start the API once (step 3), check the log line `Created the first administrator …`, then remove the password:

```powershell
dotnet user-secrets remove "Bootstrap:AdminPassword"
```

Notes
- Without `Jwt:Key`, Development uses a temporary random key (a warning is logged; sign-ins stop working after a restart).
  Outside Development a missing key stops the API from starting.
- Other settings in `appsettings.json`: `Cors:Origins` (default `http://localhost:4200`), `FileStorage:RootPath` (uploads, default `App_Data/uploads`),
  `Jwt:ExpiryMinutes` (480), `Site:TimeZone` (`Asia/Kolkata`), `Site:PublicUrl` (sitemap links).
- SQL login instead of Windows auth: set the whole connection string as a secret — `dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=…;User Id=…;Password=…;TrustServerCertificate=True"` — never commit it.
- Production: use environment variables (`ConnectionStrings__DefaultConnection`, `Jwt__Key`) or your host's secret store, serve over HTTPS and set `Cors:Origins` to the real site.

## 3. Run

```powershell
cd backend
dotnet run --project src\PropertyPro.Api              # http://localhost:5080   (profile "http")
dotnet run --project src\PropertyPro.Api -lp https    # https://localhost:7080 + http://localhost:5080
```

- OpenAPI document (Development only): http://localhost:5080/openapi/v1.json — import it into Postman / Insomnia, or open it in any OpenAPI viewer.
- Health check: http://localhost:5080/health
- Then start the Angular app (`frontend`: `npm start`) and open http://localhost:4200.

## Security

- Passwords: ASP.NET Core Identity `PasswordHasher` (PBKDF2, salted). Only hashes are stored; failed sign-ins lock the account temporarily; sign-in and public forms are rate-limited.
- JWT bearer tokens (HS256, issuer/audience/lifetime validated). The browser never sees database credentials.
- Authorization is enforced on the server by policies: **Admin** (AdminOnly), **Admin + Sales + Agent** (Staff), **Admin + Agent** (PropertyEditors), **Admin + Sales** (Managers, reports). Agents only see and change their own listings, leads, customers, visits and follow-ups (scoped in the services). Customer accounts have no admin access.
- Uploads: type whitelist + file-signature check + size limits (photos 8 MB, floor plans 10 MB, documents 15 MB). Files get random names inside `FileStorage:RootPath`; the browser can never supply a server path. Only files that belong to a record are served.
- Errors use RFC 7807 problem details: 400 (field errors), 401, 403, 404, 409 (duplicates / constraint conflicts), 429, 500 (no internal details or stack traces).
- Response headers: `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`; HSTS outside Development.

## Endpoints

All routes are under `/api`. Lists accept `page`, `pageSize` (max 200), `q` (search) and `sort`; dates are ISO-8601 UTC.
Enum values are strings (e.g. `"Available"`, `"SiteVisit"`).

### agents

| Method | Route | Access |
|---|---|---|
| GET | `/api/agents` | Admin, Sales, Agent |
| POST | `/api/agents` | Admin |
| GET | `/api/agents/paged` | Admin, Sales, Agent |
| GET | `/api/agents/{id}` | Admin |
| PUT | `/api/agents/{id}` | Admin |
| DELETE | `/api/agents/{id}` | Admin |
| POST | `/api/agents/{id}/activate` | Admin |
| POST | `/api/agents/{id}/deactivate` | Admin |
| GET | `/api/agents/{id}/impact` | Admin |
| POST | `/api/agents/{id}/photo` | Admin |
| GET | `/api/agents/{id}/profile` | Admin, Sales, Agent |

### audit-logs

| Method | Route | Access |
|---|---|---|
| GET | `/api/audit-logs` | Admin |
| GET | `/api/audit-logs/facets` | Admin |

### auth

| Method | Route | Access |
|---|---|---|
| POST | `/api/auth/change-password` | Any signed-in user |
| POST | `/api/auth/login` | Public |
| GET | `/api/auth/me` | Any signed-in user |
| PUT | `/api/auth/profile` | Any signed-in user |
| POST | `/api/auth/register` | Public |

### customers

| Method | Route | Access |
|---|---|---|
| GET | `/api/customers` | Admin, Sales, Agent |
| POST | `/api/customers` | Admin, Sales, Agent |
| GET | `/api/customers/picker` | Admin, Sales, Agent |
| GET | `/api/customers/{id}` | Admin, Sales, Agent |
| PUT | `/api/customers/{id}` | Admin, Sales, Agent |
| DELETE | `/api/customers/{id}` | Admin |
| GET | `/api/customers/{id}/profile` | Admin, Sales, Agent |

### dashboard

| Method | Route | Access |
|---|---|---|
| GET | `/api/dashboard` | Admin, Sales, Agent |
| GET | `/api/dashboard/activity` | Admin, Sales, Agent |
| GET | `/api/dashboard/conversion` | Admin, Sales, Agent |
| GET | `/api/dashboard/monthly-enquiries` | Admin, Sales, Agent |
| GET | `/api/dashboard/notifications` | Admin, Sales, Agent |
| GET | `/api/dashboard/property-status` | Admin, Sales, Agent |
| GET | `/api/dashboard/summary` | Admin, Sales, Agent |
| GET | `/api/dashboard/upcoming-visits` | Admin, Sales, Agent |

### documents

| Method | Route | Access |
|---|---|---|
| GET | `/api/documents` | Admin, Sales, Agent |

### favorites

| Method | Route | Access |
|---|---|---|
| GET | `/api/favorites` | Any signed-in user |
| POST | `/api/favorites/merge` | Any signed-in user |
| POST | `/api/favorites/{propertyId}` | Any signed-in user |
| DELETE | `/api/favorites/{propertyId}` | Any signed-in user |

### files

| Method | Route | Access |
|---|---|---|
| GET | `/api/files/agents/{storedFileName}` | Public |
| GET | `/api/files/documents/{id}` | Public |
| GET | `/api/files/media/{storedFileName}` | Public |

### follow-ups

| Method | Route | Access |
|---|---|---|
| GET | `/api/follow-ups` | Admin, Sales, Agent |
| POST | `/api/follow-ups` | Admin, Sales, Agent |
| GET | `/api/follow-ups/leads-without-next-action` | Admin, Sales, Agent |
| GET | `/api/follow-ups/overdue` | Admin, Sales, Agent |
| GET | `/api/follow-ups/summary` | Admin, Sales, Agent |
| GET | `/api/follow-ups/{id}` | Admin, Sales, Agent |
| PUT | `/api/follow-ups/{id}` | Admin, Sales, Agent |
| POST | `/api/follow-ups/{id}/cancel` | Admin, Sales, Agent |
| POST | `/api/follow-ups/{id}/complete` | Admin, Sales, Agent |
| PATCH | `/api/follow-ups/{id}/reschedule` | Admin, Sales, Agent |

### leads

| Method | Route | Access |
|---|---|---|
| GET | `/api/leads` | Admin, Sales, Agent |
| POST | `/api/leads` | Admin, Sales, Agent |
| GET | `/api/leads/board` | Admin, Sales, Agent |
| GET | `/api/leads/pipeline` | Admin, Sales, Agent |
| GET | `/api/leads/{id}` | Admin, Sales, Agent |
| PUT | `/api/leads/{id}` | Admin, Sales, Agent |
| DELETE | `/api/leads/{id}` | Admin |
| GET | `/api/leads/{id}/activities` | Admin, Sales, Agent |
| POST | `/api/leads/{id}/activities` | Admin, Sales, Agent |
| PATCH | `/api/leads/{id}/assign` | Admin, Sales, Agent |
| POST | `/api/leads/{id}/convert` | Admin, Sales, Agent |
| POST | `/api/leads/{id}/lost` | Admin, Sales, Agent |
| GET | `/api/leads/{id}/notes` | Admin, Sales, Agent |
| POST | `/api/leads/{id}/notes` | Admin, Sales, Agent |
| PATCH | `/api/leads/{id}/priority` | Admin, Sales, Agent |
| PATCH | `/api/leads/{id}/status` | Admin, Sales, Agent |

### master

| Method | Route | Access |
|---|---|---|
| GET | `/api/master/amenities` | Admin, Sales, Agent |
| POST | `/api/master/amenities` | Admin |
| PUT | `/api/master/amenities/{id}` | Admin |
| DELETE | `/api/master/amenities/{id}` | Admin |
| GET | `/api/master/lead-picker` | Admin, Sales, Agent |
| GET | `/api/master/localities` | Admin, Sales, Agent |
| POST | `/api/master/localities` | Admin |
| PUT | `/api/master/localities/{id}` | Admin |
| DELETE | `/api/master/localities/{id}` | Admin |
| GET | `/api/master/lookups` | Admin, Sales, Agent |
| GET | `/api/master/property-picker` | Admin, Sales, Agent |

### properties

| Method | Route | Access |
|---|---|---|
| GET | `/api/properties` | Admin, Sales, Agent |
| POST | `/api/properties` | Admin, Agent |
| GET | `/api/properties/counts` | Admin, Sales, Agent |
| GET | `/api/properties/featured` | Public |
| GET | `/api/properties/search` | Public |
| GET | `/api/properties/{id}` | Admin, Sales, Agent |
| PUT | `/api/properties/{id}` | Admin, Agent |
| DELETE | `/api/properties/{id}` | Admin |
| GET | `/api/properties/{id}/delete-impact` | Admin |
| POST | `/api/properties/{id}/documents` | Admin, Agent |
| PATCH | `/api/properties/{id}/documents/{documentId}` | Admin, Agent |
| DELETE | `/api/properties/{id}/documents/{documentId}` | Admin, Agent |
| PATCH | `/api/properties/{id}/featured` | Admin |
| POST | `/api/properties/{id}/media` | Admin, Agent |
| PUT | `/api/properties/{id}/media/order` | Admin, Agent |
| PUT | `/api/properties/{id}/media/sync` | Admin, Agent |
| POST | `/api/properties/{id}/media/url` | Admin, Agent |
| PUT | `/api/properties/{id}/media/{mediaId}` | Admin, Agent |
| DELETE | `/api/properties/{id}/media/{mediaId}` | Admin, Agent |
| PUT | `/api/properties/{id}/media/{mediaId}/cover` | Admin, Agent |
| PATCH | `/api/properties/{id}/status` | Admin, Agent |
| PATCH | `/api/properties/{id}/verify` | Admin |

### public

| Method | Route | Access |
|---|---|---|
| GET | `/api/public/agents` | Public |
| GET | `/api/public/agents/{id}` | Public |
| GET | `/api/public/compare` | Public |
| POST | `/api/public/contact` | Public |
| POST | `/api/public/enquiries` | Public |
| GET | `/api/public/featured` | Public |
| POST | `/api/public/list-property` | Public |
| GET | `/api/public/lookups` | Public |
| GET | `/api/public/nearby` | Public |
| GET | `/api/public/properties` | Public |
| GET | `/api/public/properties/{id}/similar` | Public |
| GET | `/api/public/properties/{slugOrId}` | Public |
| GET | `/api/public/settings` | Public |
| GET | `/api/public/sitemap.xml` | Public |
| GET | `/api/public/stats` | Public |
| POST | `/api/public/visit-requests` | Public |

### reports

| Method | Route | Access |
|---|---|---|
| GET | `/api/reports` | Admin, Sales |
| GET | `/api/reports/{key}` | Admin, Sales |
| GET | `/api/reports/{key}/csv` | Admin, Sales |
| POST | `/api/reports/{key}/exported` | Admin, Sales |

### settings

| Method | Route | Access |
|---|---|---|
| GET | `/api/settings` | Public |
| PUT | `/api/settings` | Admin |
| DELETE | `/api/settings` | Admin |

### site-visits

| Method | Route | Access |
|---|---|---|
| GET | `/api/site-visits` | Admin, Sales, Agent |
| POST | `/api/site-visits` | Admin, Sales, Agent |
| GET | `/api/site-visits/calendar` | Admin, Sales, Agent |
| GET | `/api/site-visits/{id}` | Admin, Sales, Agent |
| PUT | `/api/site-visits/{id}` | Admin, Sales, Agent |
| DELETE | `/api/site-visits/{id}` | Admin |
| PATCH | `/api/site-visits/{id}/reschedule` | Admin, Sales, Agent |
| PATCH | `/api/site-visits/{id}/status` | Admin, Sales, Agent |

### sitemap.xml

| Method | Route | Access |
|---|---|---|
| GET | `/sitemap.xml` | Public |

### users

| Method | Route | Access |
|---|---|---|
| GET | `/api/users` | Admin |
| POST | `/api/users` | Admin |
| GET | `/api/users/roles` | Admin |
| PUT | `/api/users/{id}` | Admin |
| DELETE | `/api/users/{id}` | Admin |
