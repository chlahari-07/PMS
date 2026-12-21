import { inject } from '@angular/core';
import { ActivatedRouteSnapshot, CanActivateFn, Router } from '@angular/router';
import { UserRole } from '../models/auth.model';
import { AuthService } from '../services/auth.service';

export const roleGuard: CanActivateFn = (route: ActivatedRouteSnapshot) => {
  const authService = inject(AuthService);
  const router = inject(Router);

  if (!authService.isAuthenticated()) {
    return router.createUrlTree(['/login']);
  }

  const allowedRoles = (route.data['roles'] as UserRole[] | undefined) ?? [];
  const currentRole = authService.userRole();

  if (allowedRoles.length === 0 || (currentRole && allowedRoles.includes(currentRole))) {
    return true;
  }

  if (currentRole === 'Admin') {
    return router.createUrlTree(['/admin/dashboard']);
  }
  if (currentRole === 'Doctor') {
    return router.createUrlTree(['/doctor/dashboard']);
  }
  return router.createUrlTree(['/login']);
};
