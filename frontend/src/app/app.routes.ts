import { Routes } from '@angular/router';
import { authGuard, guestGuard, permissionGuard } from './core/guards/guards';

export const routes: Routes = [
  {
    path: '',
    loadComponent: () => import('./layout/public-layout.component').then(m => m.PublicLayoutComponent),
    children: [
      { path: '', loadComponent: () => import('./features/public/home/home.component').then(m => m.HomeComponent) },
      { path: 'properties', loadComponent: () => import('./features/public/properties/property-search.component').then(m => m.PropertySearchComponent) },
      { path: 'map-search', loadComponent: () => import('./features/public/map-search/map-search.component').then(m => m.MapSearchComponent) },
      { path: 'properties/:id', loadComponent: () => import('./features/public/property-details/property-details.component').then(m => m.PropertyDetailsComponent) },
      // Legacy SEO-friendly alias (slug or id) — same page.
      { path: 'property/:slug', loadComponent: () => import('./features/public/property-details/property-details.component').then(m => m.PropertyDetailsComponent) },
      { path: 'agents', loadComponent: () => import('./features/public/agents/agents.component').then(m => m.AgentsComponent) },
      { path: 'about', loadComponent: () => import('./features/public/info/about.component').then(m => m.AboutComponent) },
      { path: 'services', loadComponent: () => import('./features/public/info/services.component').then(m => m.ServicesComponent) },
      { path: 'contact', loadComponent: () => import('./features/public/info/contact.component').then(m => m.ContactComponent) },
      { path: 'list-property', loadComponent: () => import('./features/public/info/list-property.component').then(m => m.ListPropertyComponent) },
      { path: 'compare', loadComponent: () => import('./features/public/compare/compare.component').then(m => m.CompareComponent) },
      { path: 'property-finder', loadComponent: () => import('./features/public/finder/property-finder.component').then(m => m.PropertyFinderComponent) },
      { path: 'emi-calculator', loadComponent: () => import('./features/public/info/emi-page.component').then(m => m.EmiPageComponent) },
      { path: 'favourites', loadComponent: () => import('./features/public/favourites/favourites.component').then(m => m.FavouritesComponent) },
    ]
  },
  { path: 'login', canActivate: [guestGuard], loadComponent: () => import('./features/auth/login.component').then(m => m.LoginComponent) },
  { path: 'register', canActivate: [guestGuard], loadComponent: () => import('./features/auth/register.component').then(m => m.RegisterComponent) },
  { path: 'forgot-password', canActivate: [guestGuard], data: { mode: 'forgot' }, loadComponent: () => import('./features/auth/password-reset.component').then(m => m.PasswordResetComponent) },
  { path: 'reset-password', data: { mode: 'reset' }, loadComponent: () => import('./features/auth/password-reset.component').then(m => m.PasswordResetComponent) },
  {
    path: 'admin',
    canActivate: [authGuard],
    canActivateChild: [permissionGuard],
    loadComponent: () => import('./layout/admin-layout.component').then(m => m.AdminLayoutComponent),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      { path: 'dashboard', data: { permission: 'dashboard' }, loadComponent: () => import('./features/admin/dashboard/dashboard.component').then(m => m.DashboardComponent) },
      { path: 'properties', data: { permission: 'properties.view' }, loadComponent: () => import('./features/admin/properties/property-list.component').then(m => m.PropertyListComponent) },
      { path: 'properties/new', data: { permission: 'properties.edit' }, loadComponent: () => import('./features/admin/properties/property-form.component').then(m => m.PropertyFormComponent) },
      { path: 'properties/:id/edit', data: { permission: 'properties.edit' }, loadComponent: () => import('./features/admin/properties/property-form.component').then(m => m.PropertyFormComponent) },
      { path: 'properties/:id', data: { permission: 'properties.view' }, loadComponent: () => import('./features/admin/properties/property-view.component').then(m => m.PropertyViewComponent) },
      { path: 'leads', data: { permission: 'leads' }, loadComponent: () => import('./features/admin/leads/lead-list.component').then(m => m.LeadListComponent) },
      { path: 'leads/:id', data: { permission: 'leads' }, loadComponent: () => import('./features/admin/leads/lead-detail.component').then(m => m.LeadDetailComponent) },
      { path: 'customers', data: { permission: 'customers' }, loadComponent: () => import('./features/admin/customers/customer-list.component').then(m => m.CustomerListComponent) },
      { path: 'customers/:id', data: { permission: 'customers' }, loadComponent: () => import('./features/admin/customers/customer-profile.component').then(m => m.CustomerProfileComponent) },
      { path: 'site-visits', data: { permission: 'visits' }, loadComponent: () => import('./features/admin/site-visits/site-visits.component').then(m => m.SiteVisitsComponent) },
      { path: 'follow-ups', data: { permission: 'followups' }, loadComponent: () => import('./features/admin/follow-ups/follow-ups.component').then(m => m.FollowUpsComponent) },
      { path: 'agents', data: { permission: 'agents.view' }, loadComponent: () => import('./features/admin/agents/agent-list.component').then(m => m.AgentListComponent) },
      { path: 'agents/:id', data: { permission: 'agents.view' }, loadComponent: () => import('./features/admin/agents/agent-profile.component').then(m => m.AgentProfileComponent) },
      { path: 'reports', data: { permission: 'reports' }, loadComponent: () => import('./features/admin/reports/reports.component').then(m => m.ReportsComponent) },
      { path: 'profile', data: { breadcrumb: 'My Profile' }, loadComponent: () => import('./features/admin/profile/profile.component').then(m => m.ProfileComponent) },
      { path: 'settings', data: { permission: 'settings' }, loadComponent: () => import('./features/admin/settings/settings.component').then(m => m.SettingsComponent) },
      { path: '**', loadComponent: () => import('./features/admin/admin-not-found.component').then(m => m.AdminNotFoundComponent) },
    ]
  },
  {
    path: '**',
    loadComponent: () => import('./layout/public-layout.component').then(m => m.PublicLayoutComponent),
    children: [{ path: '**', loadComponent: () => import('./features/public/not-found.component').then(m => m.NotFoundComponent) }]
  }
];
