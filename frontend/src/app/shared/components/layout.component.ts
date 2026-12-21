import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { OrderService } from '../../core/services/order.service';

interface NavItem {
  label: string;
  route: string;
  badge?: () => number;
}

@Component({
  selector: 'app-layout',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <div class="shell" [class.sidebar-open]="mobileMenuOpen()" [class.sidebar-collapsed]="sidebarCollapsed()">
      <aside class="sidebar">
        <div class="brand">
          <div class="brand-icon">Rx</div>
          <div style="flex: 1; min-width: 0;">
            <div class="brand-name">PharmaCare</div>
            <div class="brand-sub">Management System</div>
          </div>
          <button
            type="button"
            class="sidebar-close-btn"
            aria-label="Close sidebar"
            title="Close sidebar"
            (click)="closeSidebar()"
          >
            ✕
          </button>
        </div>

        <nav class="nav-list">
          @for (item of navItems(); track item.route) {
            <a
              class="nav-item"
              [routerLink]="item.route"
              routerLinkActive="active"
              (click)="mobileMenuOpen.set(false)"
            >
              <span>{{ item.label }}</span>
              @if (item.badge && item.badge() > 0) {
                <span class="nav-badge">{{ item.badge() }}</span>
              }
            </a>
          }
        </nav>

        <div class="sidebar-footer">
          <a
            class="user-card"
            [routerLink]="profileRoute()"
            routerLinkActive="active-profile"
            (click)="mobileMenuOpen.set(false)"
            title="View Profile"
          >
            <div class="user-avatar">{{ userInitials() }}</div>
            <div class="user-meta">
              <div class="user-name">{{ authService.session()?.name }}</div>
              <div class="user-role">{{ authService.userRole() }}</div>
            </div>
          </a>
          <button type="button" class="btn-logout" (click)="authService.logout()">Sign Out</button>
        </div>
      </aside>

      @if (mobileMenuOpen()) {
        <div class="mobile-overlay" (click)="mobileMenuOpen.set(false)"></div>
      }

      <div class="main-area">
        <header class="topbar">
          <button
            type="button"
            class="menu-toggle"
            aria-label="Toggle navigation"
            title="Toggle sidebar"
            (click)="toggleSidebar()"
          >
            ☰
          </button>
          <div class="topbar-right">
            <span class="role-pill">{{ authService.userRole() }} Portal</span>
          </div>
        </header>

        <main class="content">
          <router-outlet />
        </main>
      </div>
    </div>
  `,
  styles: [`
    .shell {
      display: flex;
      min-height: 100vh;
    }
    .sidebar {
      width: var(--sidebar-width);
      background: var(--navy);
      color: #e2e8f0;
      display: flex;
      flex-direction: column;
      position: fixed;
      top: 0;
      bottom: 0;
      left: 0;
      z-index: 50;
      transition: transform 0.2s ease;
    }
    .brand {
      display: flex;
      align-items: center;
      gap: 0.75rem;
      padding: 1.25rem 1.25rem 1rem;
      border-bottom: 1px solid rgba(255, 255, 255, 0.08);
    }
    .brand-icon {
      width: 38px;
      height: 38px;
      border-radius: 10px;
      background: var(--primary);
      color: #ffffff;
      display: flex;
      align-items: center;
      justify-content: center;
      font-weight: 800;
      font-size: 1rem;
    }
    .brand-name {
      font-family: 'Plus Jakarta Sans', sans-serif;
      font-weight: 700;
      font-size: 1.05rem;
      color: #ffffff;
    }
    .brand-sub {
      font-size: 0.72rem;
      color: var(--slate-400);
    }
    .nav-list {
      flex: 1;
      overflow-y: auto;
      padding: 0.9rem 0.75rem;
      display: flex;
      flex-direction: column;
      gap: 0.25rem;
    }
    .nav-item {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 0.62rem 0.85rem;
      border-radius: 8px;
      color: #cbd5e1;
      font-size: 0.875rem;
      font-weight: 500;
      transition: background 0.15s ease, color 0.15s ease;
    }
    .nav-item:hover {
      background: rgba(255, 255, 255, 0.08);
      color: #ffffff;
    }
    .nav-item.active {
      background: var(--primary);
      color: #ffffff;
      font-weight: 600;
    }
    .nav-badge {
      background: rgba(255, 255, 255, 0.2);
      color: #ffffff;
      font-size: 0.72rem;
      font-weight: 700;
      padding: 0.12rem 0.5rem;
      border-radius: 9999px;
    }
    .sidebar-footer {
      padding: 0.9rem 1rem 1.1rem;
      border-top: 1px solid rgba(255, 255, 255, 0.08);
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
    }
    .user-card {
      display: flex;
      align-items: center;
      gap: 0.65rem;
      padding: 0.45rem 0.5rem;
      border-radius: 8px;
      color: inherit;
      text-decoration: none;
      cursor: pointer;
      transition: background 0.15s ease;
    }
    .user-card:hover,
    .user-card.active-profile {
      background: rgba(255, 255, 255, 0.1);
    }
    .user-avatar {
      width: 34px;
      height: 34px;
      border-radius: 50%;
      background: var(--slate-700);
      color: #ffffff;
      display: flex;
      align-items: center;
      justify-content: center;
      font-weight: 700;
      font-size: 0.8rem;
      flex-shrink: 0;
    }
    .user-meta { overflow: hidden; }
    .user-name {
      font-size: 0.85rem;
      font-weight: 600;
      color: #ffffff;
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
    }
    .user-role {
      font-size: 0.74rem;
      color: var(--slate-400);
    }
    .btn-logout {
      width: 100%;
      padding: 0.5rem;
      border-radius: 8px;
      border: 1px solid rgba(255, 255, 255, 0.14);
      background: transparent;
      color: #e2e8f0;
      font-size: 0.825rem;
      font-weight: 600;
      cursor: pointer;
    }
    .btn-logout:hover {
      background: rgba(220, 38, 38, 0.2);
      border-color: rgba(220, 38, 38, 0.5);
      color: #ffffff;
    }
    .main-area {
      flex: 1;
      margin-left: var(--sidebar-width);
      display: flex;
      flex-direction: column;
      min-width: 0;
    }
    .topbar {
      height: var(--topbar-height);
      background: var(--surface);
      border-bottom: 1px solid var(--slate-200);
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 0 1.5rem;
      position: sticky;
      top: 0;
      z-index: 30;
    }
    .menu-toggle {
      display: inline-flex;
      align-items: center;
      justify-content: center;
      background: transparent;
      border: 1px solid var(--slate-300);
      border-radius: 6px;
      padding: 0.35rem 0.6rem;
      font-size: 1.1rem;
      color: var(--slate-700);
      cursor: pointer;
    }
    .menu-toggle:hover {
      background: var(--slate-100);
    }
    .sidebar-close-btn {
      background: transparent;
      border: none;
      color: var(--slate-400);
      font-size: 1rem;
      cursor: pointer;
      padding: 0.25rem 0.4rem;
      border-radius: 6px;
    }
    .sidebar-close-btn:hover {
      background: rgba(255, 255, 255, 0.1);
      color: #ffffff;
    }
    .shell.sidebar-collapsed .sidebar {
      transform: translateX(-100%);
    }
    .shell.sidebar-collapsed .main-area {
      margin-left: 0;
    }
    .topbar-right {
      display: flex;
      align-items: center;
      gap: 0.85rem;
      margin-left: auto;
    }
    .role-pill {
      background: var(--primary-soft);
      color: var(--primary-hover);
      border: 1px solid var(--primary-light);
      padding: 0.22rem 0.7rem;
      border-radius: 9999px;
      font-size: 0.76rem;
      font-weight: 700;
    }
    .topbar-email {
      font-size: 0.85rem;
      color: var(--slate-600);
    }
    .content {
      flex: 1;
      padding: 1.5rem;
      max-width: 1360px;
      width: 100%;
      margin: 0 auto;
    }
    .mobile-overlay {
      display: none;
    }
    @media (max-width: 900px) {
      .sidebar {
        transform: translateX(-100%);
      }
      .shell.sidebar-open .sidebar {
        transform: translateX(0);
      }
      .main-area {
        margin-left: 0;
      }
      .menu-toggle {
        display: inline-flex;
      }
      .mobile-overlay {
        display: block;
        position: fixed;
        inset: 0;
        background: rgba(15, 23, 42, 0.45);
        z-index: 40;
      }
    }
  `],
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
