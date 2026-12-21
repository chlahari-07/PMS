import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DrugService } from '../../core/services/drug.service';
import { OrderService } from '../../core/services/order.service';
import { OrderResponseDto } from '../../core/models/order.model';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-doctor-dashboard',
  standalone: true,
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Doctor Dashboard</h1>
        <p class="page-subtitle">Overview of available medicines, your cart, and recent orders</p>
      </div>
      <a routerLink="/doctor/medicines" class="btn btn-primary">Browse Medicines</a>
    </div>

    <div class="kpi-grid">
      <div class="kpi-card">
        <span class="kpi-label">Available Medicines</span>
        <span class="kpi-value">{{ availableDrugsCount() }}</span>
        <span class="kpi-meta">Ready for ordering</span>
      </div>
      <div class="kpi-card">
        <span class="kpi-label">Cart Items</span>
        <span class="kpi-value">{{ orderService.cartCount() }}</span>
        <a routerLink="/doctor/cart" class="kpi-meta">View shopping cart →</a>
      </div>
      <div class="kpi-card">
        <span class="kpi-label">Total Orders</span>
        <span class="kpi-value">{{ orders().length }}</span>
        <a routerLink="/doctor/orders" class="kpi-meta">View order history →</a>
      </div>
      <div class="kpi-card">
        <span class="kpi-label">Pending Order</span>
        <span class="kpi-value">{{ pendingOrder() ? ('#' + pendingOrder()!.orderId) : 'None' }}</span>
        @if (pendingOrder()) {
          <a routerLink="/doctor/checkout" class="kpi-meta">Complete or cancel payment →</a>
        } @else {
          <span class="kpi-meta">No pending payment</span>
        }
      </div>
    </div>

    @if (pendingOrder(); as pending) {
      <div class="alert alert-warning">
        You have a pending order <strong>#{{ pending.orderId }}</strong> totaling
        <strong>{{ pending.totalAmount | currency:'INR' }}</strong> (Payment: {{ pending.paymentStatus }}).
        <a routerLink="/doctor/checkout" style="margin-left: 0.5rem; font-weight: 700;">Go to Payment →</a>
      </div>
    }

    <div class="card">
      <div class="card-header">
        <h2 class="card-title">Recent Orders</h2>
        <a routerLink="/doctor/orders" class="btn btn-secondary btn-sm">View All</a>
      </div>

      @if (loading()) {
        <div class="loading-state">Loading dashboard...</div>
      } @else if (orders().length === 0) {
        <div class="empty-state">You have not placed any orders yet.</div>
      } @else {
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>Order #</th>
                <th>Date</th>
                <th>Items</th>
                <th>Total</th>
                <th>Order Status</th>
                <th>Payment</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              @for (order of orders().slice(0, 5); track order.orderId) {
                <tr>
                  <td><strong>#{{ order.orderId }}</strong></td>
                  <td>{{ order.orderDate | date:'medium' }}</td>
                  <td>{{ order.orderItems.length }}</td>
                  <td>{{ order.totalAmount | currency:'INR' }}</td>
                  <td><app-status-badge [status]="order.orderStatus" /></td>
                  <td><app-status-badge [status]="order.paymentStatus" /></td>
                  <td class="text-right">
                    <a [routerLink]="['/doctor/orders', order.orderId]" class="btn btn-secondary btn-sm">Details</a>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `,
})
export class DoctorDashboardComponent implements OnInit {
  private readonly drugService = inject(DrugService);
  readonly orderService = inject(OrderService);

  readonly loading = signal(true);
  readonly availableDrugsCount = signal(0);
  readonly orders = signal<OrderResponseDto[]>([]);
  readonly pendingOrder = signal<OrderResponseDto | null>(null);

  ngOnInit(): void {
    this.drugService.getAll().subscribe({
      next: (drugs) => {
        this.availableDrugsCount.set(drugs.filter((d) => d.isAvailable && !d.isExpired && d.quantity > 0).length);
      },
    });

    this.orderService.getCart().subscribe({ error: () => {} });

    this.orderService.getCurrentPendingOrder().subscribe({
      next: (order) => this.pendingOrder.set(order),
      error: () => this.pendingOrder.set(null),
    });

    this.orderService.getMyOrders().subscribe({
      next: (list) => {
        this.orders.set(list);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }
}
