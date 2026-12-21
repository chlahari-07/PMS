import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { OrderResponseDto } from '../../core/models/order.model';
import { PaymentResponseDto } from '../../core/models/payment.model';
import { OrderService } from '../../core/services/order.service';
import { PaymentService } from '../../core/services/payment.service';
import { ToastService } from '../../core/services/toast.service';
import { extractApiError } from '../../core/utils/error.util';
import { StatusBadgeComponent } from '../../shared/components/status-badge.component';

@Component({
  selector: 'app-doctor-orders',
  standalone: true,
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Order & Payment History</h1>
        <p class="page-subtitle">Track all your past and current pharmacy orders</p>
      </div>
      <a routerLink="/doctor/medicines" class="btn btn-primary">New Order</a>
    </div>

    <div class="card mb-2">
      <div class="card-header">
        <h2 class="card-title">My Orders</h2>
      </div>

      @if (loading()) {
        <div class="loading-state">Loading orders...</div>
      } @else if (orders().length === 0) {
        <div class="empty-state">No orders found.</div>
      } @else {
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>Order #</th>
                <th>Date</th>
                <th>Items</th>
                <th>Total Amount</th>
                <th>Order Status</th>
                <th>Payment Status</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              @for (order of orders(); track order.orderId) {
                <tr>
                  <td><strong>#{{ order.orderId }}</strong></td>
                  <td>{{ order.orderDate | date:'medium' }}</td>
                  <td>{{ order.orderItems.length }}</td>
                  <td>{{ order.totalAmount | currency:'INR' }}</td>
                  <td><app-status-badge [status]="order.orderStatus" /></td>
                  <td><app-status-badge [status]="order.paymentStatus" /></td>
                  <td class="text-right">
                    <div class="actions-cell" style="justify-content: flex-end;">
                      @if (order.orderStatus === 'Pending') {
                        <a routerLink="/doctor/checkout" class="btn btn-primary btn-sm">Pay / Cancel</a>
                      }
                      <a [routerLink]="['/doctor/orders', order.orderId]" class="btn btn-secondary btn-sm">Details</a>
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>

    <div class="card">
      <div class="card-header">
        <h2 class="card-title">My Payments</h2>
      </div>
      @if (payments().length === 0) {
        <div class="empty-state">No payment records yet.</div>
      } @else {
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>Payment #</th>
                <th>Order #</th>
                <th>Method</th>
                <th>Amount</th>
                <th>Date</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              @for (p of payments(); track p.paymentId) {
                <tr>
                  <td>#{{ p.paymentId }}</td>
                  <td><a [routerLink]="['/doctor/orders', p.orderId]">#{{ p.orderId }}</a></td>
                  <td>{{ p.paymentMethod }}</td>
                  <td>{{ p.amount | currency:'INR' }}</td>
                  <td>{{ p.paymentDate | date:'medium' }}</td>
                  <td><app-status-badge [status]="p.paymentStatus" /></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `,
})
export class DoctorOrdersComponent implements OnInit {
  private readonly orderService = inject(OrderService);
  private readonly paymentService = inject(PaymentService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly orders = signal<OrderResponseDto[]>([]);
  readonly payments = signal<PaymentResponseDto[]>([]);

  ngOnInit(): void {
    this.orderService.getMyOrders().subscribe({
      next: (list) => {
        this.orders.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load orders.'));
      },
    });

    this.paymentService.getMyPayments().subscribe({
      next: (list) => this.payments.set(list),
      error: () => {},
    });
  }
}
