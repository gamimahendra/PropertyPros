import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService, Permission } from '../services/auth.service';
import { NotifyService } from '../services/ui.services';

/** Admin area: requires a signed-in staff user (the API checks the role again on every request). */
export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  if (auth.isStaff()) return true;
  if (auth.isLoggedIn()) {
    inject(NotifyService).warning('The admin area is for PropertyPro staff accounts.');
    return inject(Router).createUrlTree(['/']);
  }
  return inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/** Route-level permission check (route data: { permission: 'reports' }). */
export const permissionGuard: CanActivateFn = route => {
  const auth = inject(AuthService);
  const permission = route.data['permission'] as Permission | undefined;
  if (!permission || auth.can(permission)) return true;
  inject(NotifyService).warning('You do not have access to that page.');
  return inject(Router).createUrlTree(['/admin/dashboard']);
};

/** Signed-in users skip the login / register screens. */
export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  if (!auth.isLoggedIn()) return true;
  return inject(Router).createUrlTree([auth.isStaff() ? '/admin/dashboard' : '/']);
};
