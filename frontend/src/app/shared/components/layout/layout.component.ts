import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { OrderService } from '../../../core/services/order.service';

interface NavItem {
  label: string;
  route: string;
  badge?: () => number;
}

@Component({
  selector: 'app-layout',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './layout.component.html',
  styleUrl: './layout.component.css',
})
export class LayoutComponent implements OnInit {
  readonly authService = inject(AuthService);
  private readonly orderService = inject(OrderService);
  readonly mobileMenuOpen = signal(false);
  readonly sidebarCollapsed = signal(false);

  toggleSidebar(): void {
    if (window.innerWidth <= 900) {
      this.mobileMenuOpen.update((v) => !v);
    } else {
      this.sidebarCollapsed.update((v) => !v);
    }
  }

  closeSidebar(): void {
    this.mobileMenuOpen.set(false);
    if (window.innerWidth > 900) {
      this.sidebarCollapsed.set(true);
    }
  }

  readonly userInitials = computed(() => {
    const name = this.authService.session()?.name || 'U';
    return name
      .split(' ')
      .filter(Boolean)
      .slice(0, 2)
      .map((p) => p[0].toUpperCase())
      .join('');
  });

  readonly profileRoute = computed(() =>
    this.authService.userRole() === 'Admin' ? '/admin/profile' : '/doctor/profile'
  );

  readonly navItems = computed<NavItem[]>(() => {
    if (this.authService.userRole() === 'Admin') {
      return [
        { label: 'Dashboard', route: '/admin/dashboard' },
        { label: 'Drugs', route: '/admin/drugs' },
        { label: 'Suppliers', route: '/admin/suppliers' },
        { label: 'Inventory & Inward', route: '/admin/inventory' },
        { label: 'Low Stock & Expired', route: '/admin/alerts' },
        { label: 'Orders & Pickup', route: '/admin/orders' },
        { label: 'Users', route: '/admin/users' },
        { label: 'Sales Reports', route: '/admin/reports' },
      ];
    }
    return [
      { label: 'Dashboard', route: '/doctor/dashboard' },
      { label: 'Browse Medicines', route: '/doctor/medicines' },
      { label: 'Shopping Cart', route: '/doctor/cart', badge: () => this.orderService.cartCount() },
      { label: 'Checkout & Payment', route: '/doctor/checkout' },
      { label: 'Order History', route: '/doctor/orders' },
    ];
  });

  ngOnInit(): void {
    if (this.authService.userRole() === 'Doctor') {
      this.orderService.getCart().subscribe({ error: () => {} });
    }
  }
}
