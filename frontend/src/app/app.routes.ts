import { Routes } from '@angular/router';
import { authGuard } from './core/guards/auth.guard';
import { roleGuard } from './core/guards/role.guard';
import { LayoutComponent } from './shared/components/layout/layout.component';

export const routes: Routes = [
  {
    path: 'login',
    loadComponent: () =>
      import('./features/auth/login/login.component').then((m) => m.LoginComponent),
  },
  {
    path: 'register',
    loadComponent: () =>
      import('./features/auth/register/register.component').then((m) => m.RegisterComponent),
  },
  {
    path: 'doctor',
    component: LayoutComponent,
    canActivate: [authGuard, roleGuard],
    data: { roles: ['Doctor'] },
    children: [
      { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
      {
        path: 'dashboard',
        loadComponent: () =>
          import('./features/doctor/dashboard/doctor-dashboard.component').then(
            (m) => m.DoctorDashboardComponent
          ),
      },
      {
        path: 'medicines',
        loadComponent: () =>
          import('./features/doctor/medicine-catalog/medicine-catalog.component').then(
            (m) => m.MedicineCatalogComponent
          ),
      },
      {
        path: 'medicines/:id',
        loadComponent: () =>
          import('./features/doctor/medicine-detail/medicine-detail.component').then(
            (m) => m.MedicineDetailComponent
          ),
      },
      {
        path: 'cart',
        loadComponent: () =>
          import('./features/doctor/cart/cart.component').then((m) => m.CartComponent),
      },
      {
        path: 'checkout',
        loadComponent: () =>
          import('./features/doctor/checkout-payment/checkout-payment.component').then(
            (m) => m.CheckoutPaymentComponent
          ),
      },
      {
        path: 'orders',
        loadComponent: () =>
          import('./features/doctor/orders/doctor-orders.component').then(
            (m) => m.DoctorOrdersComponent
          ),
      },
      {
        path: 'orders/:id',
        loadComponent: () =>
          import('./features/doctor/order-detail/doctor-order-detail.component').then(
            (m) => m.DoctorOrderDetailComponent
          ),
      },
      {
        path: 'profile',
        loadComponent: () =>
          import('./features/doctor/profile/doctor-profile.component').then(
            (m) => m.DoctorProfileComponent
          ),
      },
    ],
  },
  {
    path: 'admin',
    component: LayoutComponent,
    canActivate: [authGuard, roleGuard],
    data: { roles: ['Admin'] },
    children: [
      { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
      {
        path: 'dashboard',
        loadComponent: () =>
          import('./features/admin/dashboard/admin-dashboard.component').then(
            (m) => m.AdminDashboardComponent
          ),
      },
      {
        path: 'drugs',
        loadComponent: () =>
          import('./features/admin/drugs/admin-drugs.component').then(
            (m) => m.AdminDrugsComponent
          ),
      },
      {
        path: 'suppliers',
        loadComponent: () =>
          import('./features/admin/suppliers/admin-suppliers.component').then(
            (m) => m.AdminSuppliersComponent
          ),
      },
      {
        path: 'inventory',
        loadComponent: () =>
          import('./features/admin/inventory/admin-inventory.component').then(
            (m) => m.AdminInventoryComponent
          ),
      },
      {
        path: 'alerts',
        loadComponent: () =>
          import('./features/admin/alerts/admin-alerts.component').then(
            (m) => m.AdminAlertsComponent
          ),
      },
      {
        path: 'orders',
        loadComponent: () =>
          import('./features/admin/orders/admin-orders.component').then(
            (m) => m.AdminOrdersComponent
          ),
      },
      {
        path: 'users',
        loadComponent: () =>
          import('./features/admin/users/admin-users.component').then(
            (m) => m.AdminUsersComponent
          ),
      },
      {
        path: 'reports',
        loadComponent: () =>
          import('./features/admin/reports/admin-reports.component').then(
            (m) => m.AdminReportsComponent
          ),
      },
      {
        path: 'profile',
        loadComponent: () =>
          import('./features/doctor/profile/doctor-profile.component').then(
            (m) => m.DoctorProfileComponent
          ),
      },
    ],
  },
  { path: '', redirectTo: 'login', pathMatch: 'full' },
  { path: '**', redirectTo: 'login' },
];
